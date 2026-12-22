using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Abstractions;

public enum ApiKeyRevocationReason
{
    PasswordChanged,
    PasswordReset,
    SessionsRevokedByAdmin,
    AllSessionsRevoked,
    UserDeactivated,
    TwoFactorReset
}

public sealed record ApiKeyRevocation(string? UserId, ApiKeyRevocationReason Reason, int Count)
{
    public static string Label(ApiKeyRevocationReason reason) => reason switch
    {
        ApiKeyRevocationReason.PasswordChanged => "password_changed",
        ApiKeyRevocationReason.PasswordReset => "password_reset",
        ApiKeyRevocationReason.SessionsRevokedByAdmin => "sessions_revoked_by_admin",
        ApiKeyRevocationReason.AllSessionsRevoked => "all_sessions_revoked",
        ApiKeyRevocationReason.UserDeactivated => "user_deactivated",
        ApiKeyRevocationReason.TwoFactorReset => "two_factor_reset",
        _ => "unknown"
    };

    public IEnumerable<AuditEntry> ToAuditEntries(string? actorUserId, string? ipAddress, string? userAgent)
    {
        if (Count > 0)
        {
            yield return new AuditEntry(
                AuditAction.ApiKeysRevoked,
                actorUserId,
                null,
                UserId,
                null,
                ipAddress,
                userAgent,
                $"reason {Label(Reason)}; count {Count}",
                true);
        }
    }
}

public interface IApiKeyRevoker
{
    Task<ApiKeyRevocation> RevokeForUserAsync(string userId, ApiKeyRevocationReason reason, CancellationToken cancellationToken);

    Task<ApiKeyRevocation> RevokeAllAsync(ApiKeyRevocationReason reason, CancellationToken cancellationToken);

    void Completed(ApiKeyRevocation revocation);
}
