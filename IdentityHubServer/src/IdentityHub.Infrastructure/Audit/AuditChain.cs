using IdentityHub.Domain.Entities;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IdentityHub.Infrastructure.Audit;

public class AuditChain(AppDbContext context, AuditKeyProvider keys)
{
    public async Task SealAsync(IEnumerable<AuditLog> logs, CancellationToken cancellationToken)
    {
        var (sequence, hash) = await GetLastAsync(cancellationToken);

        foreach (var log in logs)
        {
            log.Sequence = ++sequence;
            log.PreviousHash = hash;
            log.HashKeyId = keys.KeyId;
            log.HashVersion = AuditHasher.CurrentVersion;
            log.Hash = hash = AuditHasher.Compute(log, keys.Key);
        }
    }

    private async Task<(long Sequence, string Hash)> GetLastAsync(CancellationToken cancellationToken)
    {
        var stored = await context.AuditLogs
            .AsNoTracking()
            .Where(log => log.Sequence != null)
            .OrderByDescending(log => log.Sequence)
            .Select(log => new { log.Sequence, log.Hash })
            .FirstOrDefaultAsync(cancellationToken);

        var tracked = context.AuditLogs.Local
            .Where(log => log.Sequence is not null && context.Entry(log).State is EntityState.Added or EntityState.Modified)
            .MaxBy(log => log.Sequence);

        if (tracked is not null && tracked.Sequence > (stored?.Sequence ?? 0))
        {
            return (tracked.Sequence!.Value, tracked.Hash!);
        }

        return stored is null ? (0, AuditHasher.Genesis) : (stored.Sequence!.Value, stored.Hash ?? string.Empty);
    }
}
