using System.Security.Claims;
using IdentityHub.Api.Authentication;
using IdentityHub.Infrastructure.Oidc;
using IdentityHub.Infrastructure.Settings;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using OpenIddict.Validation.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace IdentityHub.Api.Controllers;

[ApiExplorerSettings(IgnoreApi = true)]
public class ConnectController(
    IOpenIddictApplicationManager applications,
    IOpenIddictAuthorizationManager authorizations,
    OidcPrincipalFactory principals,
    IOptions<OidcSettings> settings,
    TimeProvider timeProvider) : ControllerBase
{
    [HttpGet("~/connect/authorize")]
    [HttpPost("~/connect/authorize")]
    public async Task<IActionResult> Authorize()
    {
        var request = HttpContext.GetOpenIddictServerRequest()
            ?? throw new InvalidOperationException("The OpenID Connect request cannot be retrieved.");

        var session = await HttpContext.AuthenticateAsync(OidcSessionDefaults.Scheme);
        var user = session.Succeeded
            ? await principals.FindActiveUserAsync(session.Principal?.FindFirst(OidcSessionDefaults.SubjectClaim)?.Value)
            : null;

        if (session.Succeeded && user is null)
        {
            await HttpContext.SignOutAsync(OidcSessionDefaults.Scheme);
        }

        if (user is null || request.HasPromptValue(PromptValues.Login))
        {
            if (request.HasPromptValue(PromptValues.None))
            {
                return ForbidWith(Errors.LoginRequired, "The user is not logged in.");
            }

            if (user is not null)
            {
                await HttpContext.SignOutAsync(OidcSessionDefaults.Scheme);
            }

            return RedirectToLoginUi(removeLoginPrompt: true);
        }

        if (user.MustChangePassword)
        {
            return ForbidWith(
                request.HasPromptValue(PromptValues.None) ? Errors.InteractionRequired : Errors.AccessDenied,
                "Change your password in IdentityHub before signing in to this application.");
        }

        var application = await applications.FindByClientIdAsync(request.ClientId!)
            ?? throw new InvalidOperationException("The client application cannot be found.");
        var applicationId = await applications.GetIdAsync(application);
        var scopes = request.GetScopes();

        object? authorization = null;

        await foreach (var item in authorizations.FindAsync(
            user.Id, applicationId, Statuses.Valid, AuthorizationTypes.Permanent, scopes))
        {
            authorization = item;
            break;
        }

        var consentRequired = await applications.HasConsentTypeAsync(application, ConsentTypes.Explicit)
            && (authorization is null || request.HasPromptValue(PromptValues.Consent));

        if (consentRequired)
        {
            return request.HasPromptValue(PromptValues.None)
                ? ForbidWith(Errors.ConsentRequired, "The user must grant consent to this application.")
                : RedirectToLoginUi(removeLoginPrompt: false);
        }

        var identity = await principals.CreateIdentityAsync(user, scopes, ReadAuthTime(session.Principal));

        authorization ??= await authorizations.CreateAsync(
            identity, user.Id, applicationId!, AuthorizationTypes.Permanent, scopes);

        identity.SetAuthorizationId(await authorizations.GetIdAsync(authorization));

        return SignIn(new ClaimsPrincipal(identity), OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    [HttpPost("~/connect/token")]
    [Produces("application/json")]
    public async Task<IActionResult> Exchange()
    {
        var request = HttpContext.GetOpenIddictServerRequest()
            ?? throw new InvalidOperationException("The OpenID Connect request cannot be retrieved.");

        if (!request.IsAuthorizationCodeGrantType() && !request.IsRefreshTokenGrantType())
        {
            return ForbidWith(Errors.UnsupportedGrantType, "The grant type is not supported.");
        }

        var result = await HttpContext.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
        var principal = result.Principal;
        var user = await principals.FindActiveUserAsync(principal?.GetClaim(Claims.Subject));

        if (principal is null
            || user is null
            || user.MustChangePassword
            || !string.Equals(principal.GetClaim(OidcPrincipalFactory.SecurityStampClaim), user.SecurityStamp, StringComparison.Ordinal))
        {
            return ForbidWith(Errors.InvalidGrant, "The token is no longer valid.");
        }

        var identity = new ClaimsIdentity(
            principal.Claims, TokenValidationParameters.DefaultAuthenticationType, Claims.Name, Claims.Role);

        await principals.ApplyProfileAsync(identity, user);

        return SignIn(new ClaimsPrincipal(identity), OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    [Authorize(AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme)]
    [HttpGet("~/connect/userinfo")]
    [HttpPost("~/connect/userinfo")]
    [Produces("application/json")]
    public async Task<IActionResult> UserInfo()
    {
        var user = await principals.FindActiveUserAsync(User.GetClaim(Claims.Subject));

        if (user is null)
        {
            return Challenge(
                new AuthenticationProperties(new Dictionary<string, string?>
                {
                    [OpenIddictValidationAspNetCoreConstants.Properties.Error] = Errors.InvalidToken,
                    [OpenIddictValidationAspNetCoreConstants.Properties.ErrorDescription] = "The token is no longer valid."
                }),
                OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme);
        }

        var claims = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            [Claims.Subject] = user.Id
        };

        if (User.HasScope(Scopes.Profile))
        {
            claims[Claims.Name] = user.FullName;
        }

        if (User.HasScope(Scopes.Email))
        {
            claims[Claims.Email] = user.Email ?? string.Empty;
            claims[Claims.EmailVerified] = user.EmailConfirmed;
        }

        if (User.HasScope(Scopes.Roles))
        {
            claims[Claims.Role] = await principals.GetRolesAsync(user);
        }

        return Ok(claims);
    }

    [HttpGet("~/connect/logout")]
    [HttpPost("~/connect/logout")]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(OidcSessionDefaults.Scheme);

        var request = HttpContext.GetOpenIddictServerRequest();

        if (!string.IsNullOrEmpty(request?.PostLogoutRedirectUri))
        {
            return SignOut(
                new AuthenticationProperties { RedirectUri = "/" },
                OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
        }

        return RedirectToLoginUi("/oidc/signed-out");
    }

    private IActionResult ForbidWith(string error, string description) =>
        Forbid(
            new AuthenticationProperties(new Dictionary<string, string?>
            {
                [OpenIddictServerAspNetCoreConstants.Properties.Error] = error,
                [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = description
            }),
            OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);

    private IActionResult RedirectToLoginUi(bool removeLoginPrompt)
    {
        var source = Request.HasFormContentType
            ? Request.Form.Select(pair => (pair.Key, pair.Value))
            : Request.Query.Select(pair => (pair.Key, pair.Value));

        var parameters = new List<KeyValuePair<string, string?>>();

        foreach (var (key, values) in source)
        {
            foreach (var value in values)
            {
                if (removeLoginPrompt && key == Parameters.Prompt)
                {
                    var remaining = (value ?? string.Empty)
                        .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                        .Where(prompt => prompt != PromptValues.Login)
                        .ToList();

                    if (remaining.Count > 0)
                    {
                        parameters.Add(new(key, string.Join(' ', remaining)));
                    }

                    continue;
                }

                parameters.Add(new(key, value));
            }
        }

        return RedirectToLoginUi("/oidc/authorize", QueryString.Create(parameters));
    }

    private IActionResult RedirectToLoginUi(string path, QueryString query = default)
    {
        var baseUrl = settings.Value.LoginUiUrl.TrimEnd('/');
        var target = $"{baseUrl}{path}{query}";

        if (Uri.TryCreate(baseUrl, UriKind.Absolute, out var allowed)
            && Uri.TryCreate(target, UriKind.Absolute, out var destination)
            && destination.GetLeftPart(UriPartial.Authority) == allowed.GetLeftPart(UriPartial.Authority))
        {
            return Redirect(destination.AbsoluteUri);
        }

        return Redirect(baseUrl);
    }

    private DateTimeOffset ReadAuthTime(ClaimsPrincipal? principal) =>
        long.TryParse(principal?.FindFirst(OidcSessionDefaults.AuthTimeClaim)?.Value, out var seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : timeProvider.GetUtcNow();
}
