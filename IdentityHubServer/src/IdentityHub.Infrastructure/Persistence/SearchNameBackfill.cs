using IdentityHub.Application.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IdentityHub.Infrastructure.Persistence;

public static class SearchNameBackfill
{
    public static async Task RunAsync(AppDbContext context, ILogger logger, CancellationToken cancellationToken)
    {
        var pending = await context.Users
            .AsNoTracking()
            .Where(user => user.SearchName == string.Empty && user.FullName != string.Empty)
            .Select(user => new { user.Id, user.FullName })
            .ToListAsync(cancellationToken);

        if (pending.Count == 0)
        {
            return;
        }

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        var sanitized = 0;
        var skipped = 0;

        foreach (var user in pending)
        {
            try
            {
                if (!UnicodeText.IsWellFormed(user.FullName))
                {
                    sanitized++;
                }

                var searchName = SearchText.Normalize(user.FullName);

                await context.Users
                    .Where(item => item.Id == user.Id)
                    .ExecuteUpdateAsync(
                        setters => setters.SetProperty(item => item.SearchName, searchName), cancellationToken);
            }
            catch (Exception)
            {
                skipped++;
            }
        }

        await transaction.CommitAsync(cancellationToken);

        if (sanitized > 0 || skipped > 0)
        {
            logger.LogWarning(
                "Search name backfill sanitized {Sanitized} malformed name(s) and skipped {Skipped}.",
                sanitized,
                skipped);
        }
    }
}
