using IdentityHub.Infrastructure.Persistence;
using IdentityHub.Infrastructure.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IdentityHub.Infrastructure.Audit;

public class AuditChainBackfill(
    AppDbContext context,
    AuditChainLock chainLock,
    AuditChain chain,
    IOptions<AuditSettings> options,
    ILogger<AuditChainBackfill> logger)
{
    public const int BatchSize = 500;

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        using (await chainLock.AcquireAsync(cancellationToken))
        {
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

            var unsealed = await context.AuditLogs.CountAsync(log => log.Hash == null, cancellationToken);

            if (unsealed == 0)
            {
                return 0;
            }

            if (await context.AuditLogs.AnyAsync(log => log.Hash != null, cancellationToken))
            {
                logger.LogWarning("AUDIT_CHAIN_UNSEALED_ROWS count={Count}", unsealed);

                return 0;
            }

            if (!options.Value.Chain.SealExistingOnStartup)
            {
                logger.LogWarning("AUDIT_CHAIN_MISSING count={Count}", unsealed);

                return 0;
            }

            var total = 0;
            var last = BatchSize;

            while (last == BatchSize)
            {
                var batch = await context.AuditLogs
                    .Where(log => log.Hash == null)
                    .OrderBy(log => log.OccurredAt)
                    .ThenBy(log => log.Id)
                    .Take(BatchSize)
                    .ToListAsync(cancellationToken);

                await chain.SealAsync(batch, cancellationToken);
                await context.SaveChangesAsync(cancellationToken);
                context.ChangeTracker.Clear();

                last = batch.Count;
                total += last;
            }

            await transaction.CommitAsync(cancellationToken);

            logger.LogWarning("AUDIT_CHAIN_BACKFILLED count={Count}", total);

            return total;
        }
    }
}
