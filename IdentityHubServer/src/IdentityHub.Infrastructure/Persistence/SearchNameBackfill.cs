using IdentityHub.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace IdentityHub.Infrastructure.Persistence;

public static class SearchNameBackfill
{
    public static async Task RunAsync(AppDbContext context, CancellationToken cancellationToken)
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

        foreach (var user in pending)
        {
            var searchName = SearchText.Normalize(user.FullName);

            await context.Users
                .Where(item => item.Id == user.Id)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(item => item.SearchName, searchName), cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }
}
