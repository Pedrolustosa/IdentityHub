using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Entities;
using IdentityHub.Infrastructure.Audit;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IdentityHub.Infrastructure.Services;

public class AuditService(
    AppDbContext context, AuditChainLock chainLock, AuditLogWriter writer, AuditFailureReporter failures) : IAuditService
{
    public async Task RecordAsync(AuditEntry entry, CancellationToken cancellationToken)
    {
        try
        {
            using (await chainLock.AcquireAsync(CancellationToken.None))
            {
                await writer.AppendAsync(entry, CancellationToken.None);
                await context.SaveChangesAsync(CancellationToken.None);
            }
        }
        catch (Exception exception)
        {
            foreach (var pending in context.ChangeTracker.Entries<AuditLog>().Where(log => log.State == EntityState.Added).ToList())
            {
                pending.State = EntityState.Detached;
            }

            failures.Report(entry.Action.ToString(), exception);
        }
    }
}
