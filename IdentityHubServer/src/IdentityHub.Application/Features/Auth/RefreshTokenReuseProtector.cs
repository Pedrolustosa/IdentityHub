using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Application.Telemetry;
using IdentityHub.Domain.Entities;
using IdentityHub.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace IdentityHub.Application.Features.Auth;

public class RefreshTokenReuseProtector(
    IRefreshTokenRepository refreshTokens,
    IAuditedTransaction transaction,
    ISessionInvalidator sessions,
    ISecurityMetrics metrics,
    ILogger<RefreshTokenReuseProtector> logger)
{
    public async Task<Result> ConfirmAsync(
        RefreshToken stored,
        RefreshTokenCommand command,
        TimeSpan age,
        CancellationToken cancellationToken)
    {
        var result = await transaction.ExecuteAsync(
            async token =>
            {
                await refreshTokens.RevokeSessionAsync(stored.UserId, stored.SessionId, token);
                await refreshTokens.SaveChangesAsync(token);

                return Result.Success();
            },
            () => new AuditEntry(
                AuditAction.RefreshTokenReuseDetected,
                stored.UserId,
                null,
                null,
                null,
                command.IpAddress,
                command.UserAgent,
                $"session {stored.SessionId.ToShortId()}; token {stored.Id:N}; ageSec {(int)age.TotalSeconds}",
                true),
            cancellationToken);

        if (!result.IsSuccess)
        {
            return result;
        }

        sessions.InvalidateSession(stored.SessionId);
        logger.LogWarning(
            "REFRESH_TOKEN_REUSE_DETECTED UserId={UserId} SessionId={SessionId}",
            stored.UserId,
            stored.SessionId);
        metrics.RefreshReuseDetected();

        return Result.Success();
    }
}
