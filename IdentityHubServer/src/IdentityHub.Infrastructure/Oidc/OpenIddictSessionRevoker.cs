using IdentityHub.Application.Abstractions;
using IdentityHub.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OpenIddict.Abstractions;

namespace IdentityHub.Infrastructure.Oidc;

public sealed class OpenIddictSessionRevoker(
    IOpenIddictTokenManager tokens,
    IOpenIddictAuthorizationManager authorizations,
    UserManager<ApplicationUser> users,
    ILogger<OpenIddictSessionRevoker> logger) : IOidcSessionRevoker
{
    private const int BatchSize = 100;

    public async Task RevokeUserAsync(string userId, CancellationToken cancellationToken)
    {
        try
        {
            await tokens.RevokeBySubjectAsync(userId, cancellationToken);
            await authorizations.RevokeBySubjectAsync(userId, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError("OIDC_SESSION_REVOKE_FAILED exception={ExceptionType}", exception.GetType().Name);
        }
    }

    public async Task RevokeAllUsersAsync(CancellationToken cancellationToken)
    {
        string? after = null;

        while (true)
        {
            List<string> batch;

            if (after is null)
            {
                batch = await users.Users.AsNoTracking()
                    .OrderBy(user => user.Id)
                    .Select(user => user.Id)
                    .Take(BatchSize)
                    .ToListAsync(cancellationToken);
            }
            else
            {
                var cursor = after;
                batch = await users.Users.AsNoTracking()
                    .Where(user => string.Compare(user.Id, cursor) > 0)
                    .OrderBy(user => user.Id)
                    .Select(user => user.Id)
                    .Take(BatchSize)
                    .ToListAsync(cancellationToken);
            }

            if (batch.Count == 0)
            {
                return;
            }

            foreach (var userId in batch)
            {
                await RevokeUserAsync(userId, cancellationToken);
            }

            after = batch[^1];
        }
    }
}
