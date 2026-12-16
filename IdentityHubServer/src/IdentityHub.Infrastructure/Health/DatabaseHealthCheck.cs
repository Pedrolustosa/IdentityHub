using IdentityHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IdentityHub.Infrastructure.Health;

public class DatabaseHealthCheck(AppDbContext context) : ReadinessCheck
{
    protected override async Task<string?> CheckAsync(CancellationToken cancellationToken)
    {
        if (!await context.Database.CanConnectAsync(cancellationToken))
        {
            return "The database is not reachable.";
        }

        await context.Database.ExecuteSqlRawAsync("SELECT 1", cancellationToken);

        return null;
    }
}
