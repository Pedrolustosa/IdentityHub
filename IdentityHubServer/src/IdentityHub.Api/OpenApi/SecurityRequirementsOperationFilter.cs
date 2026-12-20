using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace IdentityHub.Api.OpenApi;

public sealed class SecurityRequirementsOperationFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var schemes = EndpointAuthorization.Schemes(context.ApiDescription);

        if (schemes.Count == 0)
        {
            operation.Security = null;
            return;
        }

        operation.Security = schemes
            .Select(scheme => new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference(scheme, context.Document)] = []
            })
            .ToList();
    }
}
