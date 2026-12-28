using IdentityHub.Application.Abstractions;
using IdentityHub.Infrastructure.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace IdentityHub.Api.Authentication;

public static class OidcSessionEvents
{
    public static async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        var principal = context.Principal;
        var subject = principal?.FindFirst(OidcSessionDefaults.SubjectClaim)?.Value;
        var versionValue = principal?.FindFirst(OidcSessionDefaults.TokenVersionClaim)?.Value
            ?? principal?.FindFirst(JwtTokenRules.TokenVersionClaim)?.Value;

        if (string.IsNullOrWhiteSpace(subject)
            || !Guid.TryParse(principal?.FindFirst(OidcSessionDefaults.SessionIdClaim)?.Value, out var sessionId)
            || !int.TryParse(versionValue, out var tokenVersion))
        {
            await RejectAsync(context);
            return;
        }

        var validator = context.HttpContext.RequestServices.GetRequiredService<IOidcCookieValidator>();

        if (!await validator.IsValidAsync(subject, sessionId, tokenVersion, context.HttpContext.RequestAborted))
        {
            await RejectAsync(context);
        }
    }

    private static async Task RejectAsync(CookieValidatePrincipalContext context)
    {
        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(OidcSessionDefaults.Scheme);
    }
}
