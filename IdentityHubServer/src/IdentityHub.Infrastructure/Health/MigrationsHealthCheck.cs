using IdentityHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IdentityHub.Infrastructure.Health;

public class MigrationsHealthCheck(AppDbContext context) : ReadinessCheck
{
    protected override async Task<string?> CheckAsync(CancellationToken cancellationToken)
    {
        var pending = (await context.Database.GetPendingMigrationsAsync(cancellationToken)).Count();

        return pending == 0 ? null : $"{pending} pending migration(s).";
    }
}
