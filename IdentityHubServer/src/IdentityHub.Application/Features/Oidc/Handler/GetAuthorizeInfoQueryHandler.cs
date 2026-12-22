using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Oidc.Query;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Oidc.Handler;

public class GetAuthorizeInfoQueryHandler(IOidcClientService clients, IOidcConsentService consents)
    : IQueryHandler<GetAuthorizeInfoQuery, AuthorizeInfoResponse>
{
    public async Task<Result<AuthorizeInfoResponse>> HandleAsync(GetAuthorizeInfoQuery query, CancellationToken cancellationToken)
    {
        var validation = await OidcRules.ValidateAuthorizeAsync(clients, query.Request, cancellationToken);

        if (!validation.IsSuccess)
        {
            return Result<AuthorizeInfoResponse>.Failure(validation.Kind!.Value, validation.Error!, validation.Code!);
        }

        var (client, scopes) = validation.Value;

        var consentRequired = client.ConsentType == OidcConsentType.Explicit
            && (OidcRules.HasPrompt(query.Request, "consent")
                || !await consents.HasPermanentAuthorizationAsync(query.UserId, client.ClientId, scopes, cancellationToken));

        return Result<AuthorizeInfoResponse>.Success(new AuthorizeInfoResponse(
            client.ClientId, client.DisplayName, OidcScopeCatalog.Describe(scopes), consentRequired));
    }
}
