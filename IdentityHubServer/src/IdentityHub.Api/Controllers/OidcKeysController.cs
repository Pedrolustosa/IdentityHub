using IdentityHub.Api.Authentication;
using IdentityHub.Api.Authorization;
using IdentityHub.Api.Extensions;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Features.Oidc.Commands;
using IdentityHub.Application.Features.Oidc.Query;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace IdentityHub.Api.Controllers;

[ApiController]
[Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.JwtOnly)]
[Route("api/oidc/keys")]
public class OidcKeysController(
    IQueryHandler<ListOidcKeysQuery, OidcKeysResponse> listKeys,
    ICommandHandler<RotateOidcKeysCommand, OidcKeysResponse> rotateKeys) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.OidcClientsRead)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await listKeys.HandleAsync(new ListOidcKeysQuery(), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPost("rotate")]
    [HasPermission(Permissions.OidcClientsManage)]
    [EnableRateLimiting(ServiceCollectionExtensions.OidcKeyRotationPolicy)]
    public async Task<IActionResult> Rotate(CancellationToken cancellationToken)
    {
        var result = await rotateKeys.HandleAsync(
            new RotateOidcKeysCommand(User.GetUserId(), this.GetUserAgent(), this.GetIpAddress()), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }
}
