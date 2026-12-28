using System.Diagnostics;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Responses;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Application.Options;
using IdentityHub.Application.Telemetry;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IdentityHub.Application.Features.Auth.Handler;

public class LoginCommandHandler(
    IAccountService accountService,
    ICredentialService credentialService,
    ITokenService tokens,
    AuthTokenIssuer tokenIssuer,
    IRefreshTokenRepository refreshTokens,
    IAuditService audit,
    IRegistrationPolicy registration,
    ILoginThrottle throttle,
    IAuthMetrics metrics,
    IOptions<LoginThrottleOptions> throttleOptions,
    ILogger<LoginCommandHandler> logger)
    : ICommandHandler<LoginCommand, LoginResult>
{
    public const string FloodDetectedDetails = "security.login_flood_detected";

    public async Task<Result<LoginResult>> HandleAsync(LoginCommand command, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var (result, outcome) = await AuthenticateAsync(command, cancellationToken);

        metrics.LoginCompleted(outcome, Stopwatch.GetElapsedTime(started));

        return result;
    }

    private async Task<(Result<LoginResult> Result, LoginOutcome Outcome)> AuthenticateAsync(
        LoginCommand command, CancellationToken cancellationToken)
    {
        var subject = LoginThrottleSubject.ForIdentifier(command.Email);

        if (await throttle.GetBlockAsync(subject, cancellationToken) is { } remaining)
        {
            return (Blocked(remaining), LoginOutcome.Locked);
        }

        var user = await accountService.FindByEmailAsync(command.Email);

        if (user is null)
        {
            credentialService.VerifyDecoyPassword(command.Password);
            return (await RejectAsync(command, subject, null, cancellationToken), LoginOutcome.InvalidCredentials);
        }

        if (!await credentialService.CheckPasswordAsync(user.Id, command.Password))
        {
            return (await RejectAsync(command, subject, user, cancellationToken), LoginOutcome.InvalidCredentials);
        }

        await throttle.RecordSuccessAsync(subject, cancellationToken);

        if (!await accountService.IsActiveAsync(user.Id))
        {
            await RecordAsync(command, user.Id, user.Email, ErrorCodes.AccountDeactivated, false, cancellationToken);
            return (Result<LoginResult>.Failure(
                ErrorKind.Forbidden, "Account is deactivated.", ErrorCodes.AccountDeactivated), LoginOutcome.Inactive);
        }

        if (MustConfirmEmail(user))
        {
            await RecordAsync(command, user.Id, user.Email, ErrorCodes.EmailNotConfirmed, false, cancellationToken);
            return (Result<LoginResult>.Failure(
                    ErrorKind.Forbidden, "The email address has not been confirmed.", ErrorCodes.EmailNotConfirmed),
                LoginOutcome.EmailNotConfirmed);
        }

        if (user.TwoFactorEnabled)
        {
            var challenge = tokens.CreateChallengeToken(user.Id, user.TokenVersion);

            return (Result<LoginResult>.Success(LoginResult.TwoFactorRequired(challenge)),
                LoginOutcome.TwoFactorRequired);
        }

        var issued = await tokenIssuer.IssueAsync(
            user, Guid.NewGuid(), DateTime.UtcNow, command.UserAgent, command.IpAddress, cancellationToken);
        await refreshTokens.SaveChangesAsync(cancellationToken);

        await RecordAsync(command, user.Id, user.Email, null, true, cancellationToken);

        return (Result<LoginResult>.Success(LoginResult.Authenticated(issued.Tokens)), LoginOutcome.Success);
    }

    private static Result<LoginResult> Blocked(TimeSpan remaining) =>
        Result<LoginResult>.Throttled(
            remaining, "Too many failed attempts. Try again later.", ErrorCodes.LoginTemporarilyBlocked);

    private async Task<Result<LoginResult>> RejectAsync(
        LoginCommand command, LoginThrottleSubject subject, UserDto? user, CancellationToken cancellationToken)
    {
        var result = Result<LoginResult>.Failure(
            ErrorKind.Unauthorized, "Invalid email or password.", ErrorCodes.InvalidCredentials);
        var failure = await throttle.RecordFailureAsync(subject, cancellationToken);
        var allowance = await AuditAllowanceAsync(user is null, cancellationToken);

        if (allowance == FailureAudit.Suppressed)
        {
            metrics.UnknownAccountAuditSuppressed();
            return result;
        }

        if (allowance == FailureAudit.FloodDetected)
        {
            metrics.UnknownAccountAuditSuppressed();
            logger.LogWarning(
                "LOGIN_UNKNOWN_ACCOUNT_AUDIT_SUPPRESSED limit={Limit} windowMinutes={WindowMinutes}",
                throttleOptions.Value.UnknownAccountAuditLimit, throttleOptions.Value.Window.TotalMinutes);
            await audit.TryRecordAsync(
                new AuditEntry(
                    AuditAction.LoginBlocked, null, null, null, null, command.IpAddress, command.UserAgent,
                    FloodDetectedDetails, false),
                cancellationToken);
            return result;
        }

        if (failure.BlockedNow)
        {
            await audit.TryRecordAsync(
                new AuditEntry(
                    AuditAction.LoginBlocked, null, null, null, null, command.IpAddress, command.UserAgent,
                    "password", false),
                cancellationToken);
        }

        await RecordAsync(
            command, user?.Id, user?.Email ?? EmailMask.Mask(command.Email), ErrorCodes.InvalidCredentials, false,
            cancellationToken);

        return result;
    }

    private async Task<FailureAudit> AuditAllowanceAsync(bool unknownAccount, CancellationToken cancellationToken)
    {
        int? count;

        try
        {
            count = await throttle.CountAsync(
                LoginThrottleSubject.UnknownAccountFailures, unknownAccount, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("LOGIN_AUDIT_COUNTER_FAILED type={ExceptionType}", exception.GetType().Name);
            return FailureAudit.Recorded;
        }

        if (!unknownAccount)
        {
            return FailureAudit.Recorded;
        }

        var limit = throttleOptions.Value.UnknownAccountAuditLimit;

        return count switch
        {
            null => FailureAudit.Suppressed,
            var value when value <= limit => FailureAudit.Recorded,
            var value when value == limit + 1 => FailureAudit.FloodDetected,
            _ => FailureAudit.Suppressed
        };
    }

    private bool MustConfirmEmail(UserDto user) =>
        registration.RequireEmailConfirmation
        && !user.EmailConfirmed
        && !user.Roles.Contains(Roles.Admin, StringComparer.OrdinalIgnoreCase);

    private Task RecordAsync(
        LoginCommand command, string? userId, string? email, string? details, bool succeeded, CancellationToken cancellationToken)
    {
        var action = succeeded ? AuditAction.LoginSuccess : AuditAction.LoginFailed;

        return audit.TryRecordAsync(
            new AuditEntry(action, userId, email, null, null, command.IpAddress, command.UserAgent, details, succeeded),
            cancellationToken);
    }

    private enum FailureAudit
    {
        Recorded,
        FloodDetected,
        Suppressed
    }
}
