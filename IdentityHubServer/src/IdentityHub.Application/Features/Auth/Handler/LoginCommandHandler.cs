using System.Diagnostics;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Responses;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Application.Telemetry;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;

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
    IAuthMetrics metrics)
    : ICommandHandler<LoginCommand, LoginResult>
{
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
            await RecordFailureAsync(command, subject, cancellationToken);
            return (await RejectAsync(command, null, ErrorCodes.InvalidCredentials, cancellationToken),
                LoginOutcome.InvalidCredentials);
        }

        if (!await credentialService.CheckPasswordAsync(user.Id, command.Password))
        {
            await RecordFailureAsync(command, subject, cancellationToken);
            return (await RejectAsync(command, user, ErrorCodes.InvalidCredentials, cancellationToken),
                LoginOutcome.InvalidCredentials);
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
            return (Result<LoginResult>.Success(LoginResult.TwoFactorRequired(tokens.CreateChallengeToken(user.Id))),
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

    private async Task RecordFailureAsync(
        LoginCommand command, LoginThrottleSubject subject, CancellationToken cancellationToken)
    {
        var failure = await throttle.RecordFailureAsync(subject, cancellationToken);

        if (failure.BlockedNow)
        {
            await audit.TryRecordAsync(
                new AuditEntry(
                    AuditAction.LoginBlocked, null, null, null, null, command.IpAddress, command.UserAgent,
                    "password", false),
                cancellationToken);
        }
    }

    private async Task<Result<LoginResult>> RejectAsync(
        LoginCommand command, UserDto? user, string reason, CancellationToken cancellationToken)
    {
        await RecordAsync(command, user?.Id, user?.Email ?? command.Email, reason, false, cancellationToken);
        return Result<LoginResult>.Failure(
            ErrorKind.Unauthorized, "Invalid email or password.", ErrorCodes.InvalidCredentials);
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
}
