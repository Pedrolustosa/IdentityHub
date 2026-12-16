using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.Oidc.Query;
using IdentityHub.Application.Responses;

namespace IdentityHub.Application.Features.Oidc.Handler;

public class ListOidcKeysQueryHandler(IOidcKeyManager keys) : IQueryHandler<ListOidcKeysQuery, OidcKeysResponse>
{
    public Task<Result<OidcKeysResponse>> HandleAsync(ListOidcKeysQuery query, CancellationToken cancellationToken)
    {
        return Task.FromResult(Result<OidcKeysResponse>.Success(keys.GetKeys()));
    }
}
