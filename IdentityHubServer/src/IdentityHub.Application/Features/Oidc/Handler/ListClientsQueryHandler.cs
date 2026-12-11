using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Oidc.Query;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Oidc.Handler;

public class ListClientsQueryHandler(IOidcClientService clients) : IQueryHandler<ListClientsQuery, IReadOnlyList<OidcClientDto>>
{
    public async Task<Result<IReadOnlyList<OidcClientDto>>> HandleAsync(ListClientsQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<OidcClientDto>>.Success(await clients.ListAsync(cancellationToken));
}
