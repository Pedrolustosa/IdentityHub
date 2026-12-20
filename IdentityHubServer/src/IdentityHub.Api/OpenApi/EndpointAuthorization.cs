using IdentityHub.Api.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.ApiExplorer;

namespace IdentityHub.Api.OpenApi;

public static class EndpointAuthorization
{
    private static readonly IReadOnlyList<string> DefaultSchemes =
        [ApiKeyAuthenticationDefaults.JwtOnly, ApiKeyAuthenticationDefaults.Scheme];

    public static IReadOnlyList<string> Schemes(ApiDescription api)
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

    public static bool RequiresAuthorization(ApiDescription api) => Schemes(api).Count > 0;
}
