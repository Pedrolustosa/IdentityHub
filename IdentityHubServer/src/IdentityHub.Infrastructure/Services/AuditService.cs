using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Entities;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IdentityHub.Infrastructure.Services;

public class AuditService(AppDbContext context, ILogger<AuditService> logger) : IAuditService
{
    public const int EmailMaxLength = 256;
    public const int IpAddressMaxLength = 64;
    public const int UserAgentMaxLength = 512;
    public const int DetailsMaxLength = 1000;

    public async Task RecordAsync(AuditEntry entry, CancellationToken cancellationToken)
    {
        AuditLog? log = null;

        try
        {
            log = new AuditLog
            {
                Id = Guid.NewGuid(),
                OccurredAt = DateTime.UtcNow,
                Action = entry.Action,
                ActorUserId = entry.ActorUserId,
                ActorEmail = Truncate(entry.ActorEmail ?? await FindEmailAsync(entry.ActorUserId, cancellationToken), EmailMaxLength),
                TargetUserId = entry.TargetUserId,
                TargetEmail = Truncate(entry.TargetEmail ?? await FindEmailAsync(entry.TargetUserId, cancellationToken), EmailMaxLength),
                IpAddress = Truncate(entry.IpAddress, IpAddressMaxLength),
                UserAgent = Truncate(entry.UserAgent, UserAgentMaxLength),
                Details = Truncate(entry.Details, DetailsMaxLength),
                Succeeded = entry.Succeeded
            };

            context.AuditLogs.Add(log);
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception)
        {
            if (log is not null)
            {
                context.Entry(log).State = EntityState.Detached;
            }

            logger.LogError(exception, "Failed to record audit event {Action}.", entry.Action);
        }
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

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return value.Length <= maxLength ? value : value[..maxLength];
    }
}
