using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Application.Responses;
using IdentityHub.Application.Telemetry;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Auth.Handler;

public class TwoFactorLoginCommandHandler(
    IIdentityService identity,
    ITokenService tokens,
    AuthTokenIssuer tokenIssuer,
    IRefreshTokenRepository refreshTokens,
    IAuditService audit,
    IAuthMetrics metrics)
    : ICommandHandler<TwoFactorLoginCommand, AuthResponse>
{
    public async Task<Result<AuthResponse>> HandleAsync(TwoFactorLoginCommand command, CancellationToken cancellationToken)
    {
        var userId = tokens.ValidateChallengeToken(command.ChallengeToken);
        var user = userId is null ? null : await identity.FindByIdAsync(userId);

        if (user is null || !user.TwoFactorEnabled)
        {
            return Result<AuthResponse>.Failure(
                ErrorKind.Unauthorized, "The verification session is invalid or has expired.", ErrorCodes.InvalidChallenge);
        }

        if (!await identity.IsActiveAsync(user.Id))
        {
            await RecordFailureAsync(command, user, ErrorCodes.AccountDeactivated, cancellationToken);
            return Result<AuthResponse>.Failure(ErrorKind.Forbidden, "Account is deactivated.", ErrorCodes.AccountDeactivated);
        }

        if (await identity.IsLockedOutAsync(user.Id))
        {
            await RecordFailureAsync(command, user, ErrorCodes.TwoFactorLockedOut, cancellationToken);
            return Result<AuthResponse>.Failure(
                ErrorKind.Unauthorized, "Too many invalid codes. Try again later.", ErrorCodes.TwoFactorLockedOut);
        }

        var usesRecoveryCode = string.IsNullOrWhiteSpace(command.Code);
        var valid = usesRecoveryCode
            ? await identity.RedeemRecoveryCodeAsync(user.Id, command.RecoveryCode ?? string.Empty)
            : await identity.VerifyAuthenticatorCodeAsync(user.Id, command.Code!);

        if (!valid)
        {
            await identity.RecordAccessFailedAsync(user.Id);
            metrics.TwoFactorFailed();
            await RecordFailureAsync(command, user, ErrorCodes.InvalidTwoFactorCode, cancellationToken);
            return Result<AuthResponse>.Failure(
                ErrorKind.Unauthorized, "Invalid verification code.", ErrorCodes.InvalidTwoFactorCode);
        }

        await identity.ResetAccessFailedCountAsync(user.Id);

        var issued = await tokenIssuer.IssueAsync(
            user, Guid.NewGuid(), DateTime.UtcNow, command.UserAgent, command.IpAddress, cancellationToken);
        await refreshTokens.SaveChangesAsync(cancellationToken);

        await audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.LoginSuccess, user.Id, user.Email, null, null, command.IpAddress, command.UserAgent,
                usesRecoveryCode ? "recovery_code" : "two_factor", true),
            cancellationToken);

        return Result<AuthResponse>.Success(issued.Response);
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
