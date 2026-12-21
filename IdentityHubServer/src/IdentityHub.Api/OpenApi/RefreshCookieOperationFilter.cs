using System.Globalization;
using System.Text.Json.Nodes;
using IdentityHub.Api.Security;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace IdentityHub.Api.OpenApi;

public sealed class RefreshCookieOperationFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var metadata = context.ApiDescription.ActionDescriptor.EndpointMetadata;
        operation.Responses ??= new OpenApiResponses();

        if (metadata.OfType<CookieCsrfGuardAttribute>().Any())
        {
            operation.Parameters ??= new List<IOpenApiParameter>();
            operation.Parameters.Add(new OpenApiParameter
            {
                Name = CookieCsrfGuard.HeaderName,
                In = ParameterLocation.Header,
                Required = true,
                Description = "Fixed client marker required on cookie-authenticated calls.",
                Schema = new OpenApiSchema
                {
                    Type = JsonSchemaType.String,
                    Enum = [JsonValue.Create(CookieCsrfGuard.HeaderValue)!]
                }
            });

            Describe(operation, "403", "The request failed the cross-site checks (code csrf_rejected).");
            Describe(
                operation,
                "401",
                "The refresh token cookie is missing (code refresh_token_missing) or no longer valid; the cookie is cleared.");
        }

        if (metadata.OfType<SetsRefreshCookieAttribute>().FirstOrDefault() is not { } sets)
        {
            return;
        }

        foreach (var status in sets.StatusCodes)
        {
            var key = status.ToString(CultureInfo.InvariantCulture);

            if (operation.Responses.TryGetValue(key, out var found) && found is OpenApiResponse response)
            {
                response.Headers ??= new Dictionary<string, IOpenApiHeader>();
                response.Headers["Set-Cookie"] = new OpenApiHeader
                {
                    Description = "Sets or clears the HttpOnly refresh token cookie.",
                    Schema = new OpenApiSchema { Type = JsonSchemaType.String }
                };
            }
        }
    }

    public static void Describe(OpenApiOperation operation, string status, string description)
    {
        if (operation.Responses!.TryGetValue(status, out var found) && found is OpenApiResponse response)
        {
            response.Description = description;
        }
    }
}
