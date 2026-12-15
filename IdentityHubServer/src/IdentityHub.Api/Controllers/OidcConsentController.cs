using IdentityHub.Api.Authentication;
using IdentityHub.Api.Extensions;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Oidc.Commands;
using IdentityHub.Application.Features.Oidc.Query;
using IdentityHub.Application.Requests;
using IdentityHub.Application.Responses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IdentityHub.Api.Controllers;

[ApiController]
[Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.JwtOnly)]
[Route("api/oidc")]
public class OidcConsentController(
    IQueryHandler<GetAuthorizeInfoQuery, AuthorizeInfoResponse> getAuthorizeInfo,
    ICommandHandler<GrantConsentCommand, Unit> grantConsent,
    ICommandHandler<DenyConsentCommand, DenyConsentResponse> denyConsent,
    IQueryHandler<ListMyAuthorizationsQuery, IReadOnlyList<OidcAuthorizationDto>> listMyAuthorizations,
    ICommandHandler<RevokeAuthorizationCommand, Unit> revokeAuthorization) : ControllerBase
{
    [HttpGet("authorize-info")]
    public async Task<IActionResult> GetAuthorizeInfo(CancellationToken cancellationToken)
    {
        var result = await getAuthorizeInfo.HandleAsync(
            new GetAuthorizeInfoQuery(User.GetUserId(), ReadAuthorizeRequest()), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPost("consents")]
    public async Task<IActionResult> Grant(GrantConsentRequest request, CancellationToken cancellationToken)
    {
        var result = await grantConsent.HandleAsync(
            new GrantConsentCommand(User.GetUserId(), request.ClientId, request.Scopes, this.GetUserAgent(), this.GetIpAddress()),
            cancellationToken);

        return result.IsSuccess ? NoContent() : this.ToProblem(result);
    }

    [HttpPost("consents/deny")]
    public async Task<IActionResult> Deny(CancellationToken cancellationToken)
    {
        var result = await denyConsent.HandleAsync(
            new DenyConsentCommand(
                ReadAuthorizeRequest(), User.GetUserId(), this.GetUserAgent(), this.GetIpAddress()),
            cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpGet("my-authorizations")]
    public async Task<IActionResult> ListMine(CancellationToken cancellationToken)
    {
        var result = await listMyAuthorizations.HandleAsync(new ListMyAuthorizationsQuery(User.GetUserId()), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpDelete("my-authorizations/{id}")]
    public async Task<IActionResult> Revoke(string id, CancellationToken cancellationToken)
    {
        var result = await revokeAuthorization.HandleAsync(
            new RevokeAuthorizationCommand(User.GetUserId(), id, this.GetUserAgent(), this.GetIpAddress()), cancellationToken);

        return result.IsSuccess ? NoContent() : this.ToProblem(result);
    }

    private AuthorizeRequestDto ReadAuthorizeRequest()
    {
        string? Read(string name) => Request.Query.TryGetValue(name, out var values) && values.Count == 1 ? values[0] : null;

        return new AuthorizeRequestDto(
            Read("client_id"),
            Read("redirect_uri"),
            Read("response_type"),
            Read("scope"),
            Read("code_challenge"),
            Read("code_challenge_method"),
            Read("prompt"),
            Read("state"));
    }
}
