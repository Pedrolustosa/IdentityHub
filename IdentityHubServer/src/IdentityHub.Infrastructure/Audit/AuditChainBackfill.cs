using IdentityHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IdentityHub.Infrastructure.Audit;

public class AuditChainBackfill(
    AppDbContext context, AuditChainLock chainLock, AuditChain chain, ILogger<AuditChainBackfill> logger)
{
    public const int BatchSize = 500;

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        using (await chainLock.AcquireAsync(cancellationToken))
        {
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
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

            if (total > 0)
            {
                logger.LogInformation("AUDIT_CHAIN_BACKFILLED count={Count}", total);
            }

            return total;
        }
    }
}
