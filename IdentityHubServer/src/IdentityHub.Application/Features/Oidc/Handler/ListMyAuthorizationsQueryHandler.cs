using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Oidc.Query;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Oidc.Handler;

public class ListMyAuthorizationsQueryHandler(IOidcConsentService consents)
    : IQueryHandler<ListMyAuthorizationsQuery, IReadOnlyList<OidcAuthorizationDto>>
{
    public async Task<Result<IReadOnlyList<OidcAuthorizationDto>>> HandleAsync(
        ListMyAuthorizationsQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<OidcAuthorizationDto>>.Success(await consents.ListForUserAsync(query.UserId, cancellationToken));
}
