using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Application.Responses;
using IdentityHub.Application.Telemetry;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Auth.Handler;

public class TwoFactorLoginCommandHandler(
    IAccountService accountService,
    ITwoFactorService twoFactorService,
    ITokenService tokens,
    AuthTokenIssuer tokenIssuer,
    IRefreshTokenRepository refreshTokens,
    IAuditService audit,
    ILoginThrottle throttle,
    IAuthMetrics metrics)
    : ICommandHandler<TwoFactorLoginCommand, AuthTokens>
{
    public async Task<Result<AuthTokens>> HandleAsync(TwoFactorLoginCommand command, CancellationToken cancellationToken)
    {
        var challenge = tokens.ValidateChallengeToken(command.ChallengeToken);
        var user = challenge is null ? null : await accountService.FindByIdAsync(challenge.UserId);

        if (user is null || !user.TwoFactorEnabled || user.TokenVersion != challenge!.TokenVersion)
        {
            return Result<AuthTokens>.Failure(
                ErrorKind.Unauthorized, "The verification session is invalid or has expired.", ErrorCodes.InvalidChallenge);
        }

        if (!await accountService.IsActiveAsync(user.Id))
        {
            await RecordFailureAsync(command, user, ErrorCodes.AccountDeactivated, cancellationToken);
            return Result<AuthTokens>.Failure(ErrorKind.Forbidden, "Account is deactivated.", ErrorCodes.AccountDeactivated);
        }

        var subject = LoginThrottleSubject.ForUser(user.Id);

        if (await throttle.GetBlockAsync(subject, cancellationToken) is { } remaining)
        {
            return Result<AuthTokens>.Throttled(
                remaining, "Too many failed attempts. Try again later.", ErrorCodes.LoginTemporarilyBlocked);
        }

        var usesRecoveryCode = string.IsNullOrWhiteSpace(command.Code);
        var valid = usesRecoveryCode
            ? await twoFactorService.RedeemRecoveryCodeAsync(user.Id, command.RecoveryCode ?? string.Empty)
            : await twoFactorService.VerifyAuthenticatorCodeAsync(user.Id, command.Code!);

        if (!valid)
        {
            metrics.TwoFactorFailed();
            await RecordFailureAsync(command, user, ErrorCodes.InvalidTwoFactorCode, cancellationToken);

            if ((await throttle.RecordFailureAsync(subject, cancellationToken)).BlockedNow)
            {
                await audit.TryRecordAsync(
                    new AuditEntry(
                        AuditAction.LoginBlocked, user.Id, null, null, null, command.IpAddress, command.UserAgent,
                        "two_factor", false),
                    cancellationToken);
            }

            return Result<AuthTokens>.Failure(
                ErrorKind.Unauthorized, "Invalid verification code.", ErrorCodes.InvalidTwoFactorCode);
        }

        await throttle.RecordSuccessAsync(subject, cancellationToken);

        var issued = await tokenIssuer.IssueAsync(
            user, Guid.NewGuid(), DateTime.UtcNow, command.UserAgent, command.IpAddress, cancellationToken);
        await refreshTokens.SaveChangesAsync(cancellationToken);

        await audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.LoginSuccess, user.Id, user.Email, null, null, command.IpAddress, command.UserAgent,
                usesRecoveryCode ? "recovery_code" : "two_factor", true),
            cancellationToken);

        return Result<AuthTokens>.Success(issued.Tokens);
    }

    private Task RecordFailureAsync(
        TwoFactorLoginCommand command, UserDto user, string details, CancellationToken cancellationToken)
    {
        return audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.TwoFactorLoginFailed, user.Id, user.Email, null, null, command.IpAddress, command.UserAgent,
                details, false),
            cancellationToken);
    }
}
