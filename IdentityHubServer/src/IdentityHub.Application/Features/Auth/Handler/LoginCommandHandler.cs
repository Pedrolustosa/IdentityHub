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
    IIdentityService identity,
    ITokenService tokens,
    AuthTokenIssuer tokenIssuer,
    IRefreshTokenRepository refreshTokens,
    IAuditService audit,
    IRegistrationPolicy registration,
    IAuthMetrics metrics)
    : ICommandHandler<LoginCommand, LoginResponse>
{
    public async Task<Result<LoginResponse>> HandleAsync(LoginCommand command, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var (result, outcome) = await AuthenticateAsync(command, cancellationToken);

        metrics.LoginCompleted(outcome, Stopwatch.GetElapsedTime(started));

        return result;
    }

    private async Task<(Result<LoginResponse> Result, LoginOutcome Outcome)> AuthenticateAsync(
        LoginCommand command, CancellationToken cancellationToken)
    {
        var user = await identity.FindByEmailAsync(command.Email);

        if (user is null)
        {
            identity.VerifyDecoyPassword(command.Password);
            return (await RejectAsync(command, null, ErrorCodes.InvalidCredentials, cancellationToken),
                LoginOutcome.InvalidCredentials);
        }

        if (await identity.IsLockedOutAsync(user.Id))
        {
            identity.VerifyDecoyPassword(command.Password);
            return (await RejectAsync(command, user, ErrorCodes.LockedOut, cancellationToken), LoginOutcome.Locked);
        }

        if (!await identity.CheckPasswordAsync(user.Id, command.Password))
        {
            await identity.RecordAccessFailedAsync(user.Id);
            return (await RejectAsync(command, user, ErrorCodes.InvalidCredentials, cancellationToken),
                LoginOutcome.InvalidCredentials);
        }

        if (!await identity.IsActiveAsync(user.Id))
        {
            await RecordAsync(command, user.Id, user.Email, ErrorCodes.AccountDeactivated, false, cancellationToken);
            return (Result<LoginResponse>.Failure(
                ErrorKind.Forbidden, "Account is deactivated.", ErrorCodes.AccountDeactivated), LoginOutcome.Inactive);
        }

        if (MustConfirmEmail(user))
        {
            await RecordAsync(command, user.Id, user.Email, ErrorCodes.EmailNotConfirmed, false, cancellationToken);
            return (Result<LoginResponse>.Failure(
                    ErrorKind.Forbidden, "The email address has not been confirmed.", ErrorCodes.EmailNotConfirmed),
                LoginOutcome.EmailNotConfirmed);
        }

        if (user.TwoFactorEnabled)
        {
            return (Result<LoginResponse>.Success(LoginResponse.TwoFactorRequired(tokens.CreateChallengeToken(user.Id))),
                LoginOutcome.TwoFactorRequired);
        }

        await identity.ResetAccessFailedCountAsync(user.Id);

        var issued = await tokenIssuer.IssueAsync(
            user, Guid.NewGuid(), DateTime.UtcNow, command.UserAgent, command.IpAddress, cancellationToken);
        await refreshTokens.SaveChangesAsync(cancellationToken);

        await RecordAsync(command, user.Id, user.Email, null, true, cancellationToken);

        return (Result<LoginResponse>.Success(LoginResponse.Authenticated(issued.Response)), LoginOutcome.Success);
    }

    private async Task<Result<LoginResponse>> RejectAsync(
        LoginCommand command, UserDto? user, string reason, CancellationToken cancellationToken)
    {
        await RecordAsync(command, user?.Id, user?.Email ?? command.Email, reason, false, cancellationToken);
        return Result<LoginResponse>.Failure(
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
