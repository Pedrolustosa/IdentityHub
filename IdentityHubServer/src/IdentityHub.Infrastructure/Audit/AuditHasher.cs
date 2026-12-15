using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using IdentityHub.Domain.Entities;

namespace IdentityHub.Infrastructure.Audit;

public static class AuditHasher
{
    public const int CurrentVersion = 1;
    public const string Genesis = "GENESIS";

    public static string Compute(AuditLog log, byte[] key)
    {
        return Convert.ToHexStringLower(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(Canonicalize(log))));
    }

    public static string Canonicalize(AuditLog log)
    {
        var fields = new (string Name, string? Value)[]
        {
            (nameof(AuditLog.HashVersion), log.HashVersion.ToString(CultureInfo.InvariantCulture)),
            (nameof(AuditLog.HashKeyId), log.HashKeyId),
            (nameof(AuditLog.Sequence), log.Sequence?.ToString(CultureInfo.InvariantCulture)),
            (nameof(AuditLog.PreviousHash), log.PreviousHash),
            (nameof(AuditLog.Id), log.Id.ToString("D")),
            (nameof(AuditLog.OccurredAt), ToUtc(log.OccurredAt).ToString("O", CultureInfo.InvariantCulture)),
            (nameof(AuditLog.Action), log.Action.ToString()),
            (nameof(AuditLog.ActorUserId), log.ActorUserId),
            (nameof(AuditLog.ActorEmail), log.ActorEmail),
            (nameof(AuditLog.TargetUserId), log.TargetUserId),
            (nameof(AuditLog.TargetEmail), log.TargetEmail),
            (nameof(AuditLog.IpAddress), log.IpAddress),
            (nameof(AuditLog.UserAgent), log.UserAgent),
            (nameof(AuditLog.Details), log.Details),
            (nameof(AuditLog.Succeeded), log.Succeeded ? "true" : "false")
        };

        return string.Join('\n', fields.Select(field => $"{field.Name}={Escape(field.Value)}"));
    }

    private static DateTime ToUtc(DateTime value)
    {
        return value.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(value, DateTimeKind.Utc)
            : value.ToUniversalTime();
    }

    private static string Escape(string? value)
    {
        return (value ?? string.Empty)
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);
    }
}
