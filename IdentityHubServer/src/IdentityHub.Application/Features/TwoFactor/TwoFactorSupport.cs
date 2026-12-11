using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.TwoFactor;

public static class TwoFactorSupport
{
    public static async Task RevokeOtherSessionsAsync(
        this IRefreshTokenRepository refreshTokens, string userId, Guid? sessionId, CancellationToken cancellationToken)
    {
        if (sessionId is { } current)
        {
            await refreshTokens.RevokeOtherSessionsAsync(userId, current, cancellationToken);
        }
        else
        {
            await refreshTokens.RevokeAllForUserAsync(userId, cancellationToken);
        }

        await refreshTokens.SaveChangesAsync(cancellationToken);
    }

    public static Task RecordTwoFactorAsync(
        this IAuditService audit,
        AuditAction action,
        string userId,
        string? userAgent,
        string? ipAddress,
        string? details,
        bool succeeded,
        CancellationToken cancellationToken)
    {
        return audit.TryRecordAsync(
            new AuditEntry(action, userId, null, userId, null, ipAddress, userAgent, details, succeeded),
            cancellationToken);
    }

    public static async Task<bool> VerifyCodeOrRecoveryAsync(this IIdentityService identity, string userId, string code)
    {
        var trimmed = code.Trim();

        return IsTotp(trimmed)
            ? await identity.VerifyAuthenticatorCodeAsync(userId, trimmed)
            : await identity.RedeemRecoveryCodeAsync(userId, trimmed);
    }

    public static bool IsTotp(string code)
    {
        return code.Length == 6 && code.All(char.IsAsciiDigit);
    }
}
