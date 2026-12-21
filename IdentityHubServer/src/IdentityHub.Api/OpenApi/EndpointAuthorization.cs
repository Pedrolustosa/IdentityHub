using IdentityHub.Api.Authentication;
using IdentityHub.Api.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.ApiExplorer;

namespace IdentityHub.Api.OpenApi;

public static class EndpointAuthorization
{
    private static readonly IReadOnlyList<string> DefaultSchemes =
        [ApiKeyAuthenticationDefaults.JwtOnly, ApiKeyAuthenticationDefaults.Scheme];

    public static IReadOnlyList<string> Schemes(ApiDescription api)
    {
        if (api.ActionDescriptor.EndpointMetadata.OfType<CookieCsrfGuardAttribute>().Any())
        {
            return [RefreshCookieOptions.SchemeName];
        }

        return AuthorizationSchemes(api);
    }

    public static bool RequiresAuthorization(ApiDescription api) => AuthorizationSchemes(api).Count > 0;

    private static IReadOnlyList<string> AuthorizationSchemes(ApiDescription api)
    {
        var metadata = api.ActionDescriptor.EndpointMetadata;

        if (metadata.OfType<IAllowAnonymous>().Any())
        {
            return [];
        }

        var authorize = metadata.OfType<IAuthorizeData>().ToList();

        if (authorize.Count == 0)
        {
            return [];
        }

        var schemes = authorize
            .SelectMany(item => (item.AuthenticationSchemes ?? string.Empty)
                .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        return schemes.Count == 0 ? DefaultSchemes : schemes;
    }
}
