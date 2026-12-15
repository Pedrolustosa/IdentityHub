using IdentityHub.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace IdentityHub.Infrastructure.Persistence;

public sealed class AuditImmutabilityInterceptor : SaveChangesInterceptor
{
    public const string ErrorMessage = "audit_log_is_immutable";
    public static readonly AuditImmutabilityInterceptor Instance = new();

    private AuditImmutabilityInterceptor()
    {
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        EnsureUntouched(eventData.Context);

        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        EnsureUntouched(eventData.Context);

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private static void EnsureUntouched(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var violated = context.ChangeTracker.Entries<AuditLog>().Any(entry =>
            entry.State is EntityState.Modified or EntityState.Deleted
            && entry.Property(log => log.Hash).OriginalValue is not null);

        if (violated)
        {
            throw new InvalidOperationException(ErrorMessage);
        }
    }
}
