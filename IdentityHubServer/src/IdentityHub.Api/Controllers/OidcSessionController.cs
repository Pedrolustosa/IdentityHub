using System.Security.Claims;
using IdentityHub.Api.Authentication;
using IdentityHub.Api.Extensions;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Infrastructure.Services;
using IdentityHub.Infrastructure.Settings;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace IdentityHub.Api.Controllers;

[ApiController]
[Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.JwtOnly)]
[Route("api/oidc/session")]
public class OidcSessionController(
    IAccountService accountService,
    ICredentialService credentialService,
    IOptions<OidcSettings> settings,
    TimeProvider timeProvider) : ControllerBase
{
    [HttpPost]
    [EndpointSummary("Start the identity provider session")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Create()
    {
        var userId = User.GetUserId();
        var tokenVersion = User.FindFirst(JwtTokenRules.TokenVersionClaim)?.Value;

        if (string.IsNullOrWhiteSpace(tokenVersion)
            || User.GetSessionId() is not { } sessionId
            || !await accountService.IsActiveAsync(userId)
            || await credentialService.IsLockedOutAsync(userId))
        {
            return this.ToProblem(Result.Failure(ErrorKind.Forbidden, "This account cannot start a session.", ErrorCodes.SessionNotAllowed));
        }

        var now = timeProvider.GetUtcNow();
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(OidcSessionDefaults.SubjectClaim, userId),
                new Claim(OidcSessionDefaults.AuthTimeClaim, now.ToUnixTimeSeconds().ToString()),
                new Claim(OidcSessionDefaults.TokenVersionClaim, tokenVersion),
                new Claim(OidcSessionDefaults.SessionIdClaim, sessionId.ToString())
            ],
            OidcSessionDefaults.Scheme,
            OidcSessionDefaults.SubjectClaim,
            null));

        await HttpContext.SignInAsync(OidcSessionDefaults.Scheme, principal, new AuthenticationProperties
        {
            IsPersistent = true,
            AllowRefresh = false,
            IssuedUtc = now,
            ExpiresUtc = now.AddHours(settings.Value.IdpSessionHours)
        });

        return NoContent();
    }

    [HttpDelete]
    [AllowAnonymous]
    [EndpointSummary("End the identity provider session")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete()
    {
        await HttpContext.SignOutAsync(OidcSessionDefaults.Scheme);

        return NoContent();
    }
}
