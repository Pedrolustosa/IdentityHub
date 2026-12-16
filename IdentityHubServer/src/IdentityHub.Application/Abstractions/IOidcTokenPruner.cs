namespace IdentityHub.Application.Abstractions;

public interface IOidcTokenPruner
{
    Task<(long Tokens, long Authorizations)> PruneAsync(DateTimeOffset threshold, CancellationToken cancellationToken);
}
