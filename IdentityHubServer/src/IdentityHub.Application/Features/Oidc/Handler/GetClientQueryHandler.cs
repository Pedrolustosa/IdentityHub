using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Oidc.Query;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Oidc.Handler;

public class GetClientQueryHandler(IOidcClientService clients) : IQueryHandler<GetClientQuery, OidcClientDetailResponse>
{
    public async Task<Result<OidcClientDetailResponse>> HandleAsync(GetClientQuery query, CancellationToken cancellationToken)
    {
        var client = await clients.GetAsync(query.Id, cancellationToken);

        if (client is null)
        {
            return OidcRules.ClientNotFound<OidcClientDetailResponse>();
        }

        var issuer = clients.Issuer.TrimEnd('/');

        return Result<OidcClientDetailResponse>.Success(
            new OidcClientDetailResponse(client, issuer, $"{issuer}/.well-known/openid-configuration"));
    }
}
