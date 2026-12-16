using IdentityHub.Application.Abstractions;
using OpenIddict.Abstractions;

namespace IdentityHub.Infrastructure.Oidc;

public sealed class OpenIddictTokenPruner(
    IOpenIddictTokenManager tokens,
    IOpenIddictAuthorizationManager authorizations) : IOidcTokenPruner
{
    public async Task<(long Tokens, long Authorizations)> PruneAsync(
        DateTimeOffset threshold, CancellationToken cancellationToken)
    {
        var removedTokens = await tokens.PruneAsync(threshold, cancellationToken);
        var removedAuthorizations = await authorizations.PruneAsync(threshold, cancellationToken);

        return (removedTokens, removedAuthorizations);
    }
}
