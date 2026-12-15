using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Entities;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IdentityHub.Infrastructure.Audit;

public class AuditLogWriter(AppDbContext context, AuditChain chain)
{
    public const int EmailMaxLength = 256;
    public const int IpAddressMaxLength = 64;
    public const int UserAgentMaxLength = 512;

    public async Task<AuditLog> AppendAsync(AuditEntry entry, CancellationToken cancellationToken)
    {
        var log = new AuditLog
        {
            Id = Guid.NewGuid(),
            OccurredAt = DateTime.UtcNow,
            Action = entry.Action,
            ActorUserId = entry.ActorUserId,
            ActorEmail = AuditMetadataSanitizer.Truncate(
                entry.ActorEmail ?? await FindEmailAsync(entry.ActorUserId, cancellationToken), EmailMaxLength),
            TargetUserId = entry.TargetUserId,
            TargetEmail = AuditMetadataSanitizer.Truncate(
                entry.TargetEmail ?? await FindEmailAsync(entry.TargetUserId, cancellationToken), EmailMaxLength),
            IpAddress = AuditMetadataSanitizer.Truncate(entry.IpAddress, IpAddressMaxLength),
            UserAgent = AuditMetadataSanitizer.Truncate(entry.UserAgent, UserAgentMaxLength),
            Details = AuditMetadataSanitizer.Sanitize(entry.Details),
            Succeeded = entry.Succeeded
        };

        await chain.SealAsync([log], cancellationToken);
        context.AuditLogs.Add(log);

        return log;
    }

    private async Task<string?> FindEmailAsync(string? userId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return null;
        }

        return await context.Users
            .AsNoTracking()
            .Where(user => user.Id == userId)
            .Select(user => user.Email)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
