using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace IdentityHub.Api.OpenApi;

public sealed class StandardResponsesOperationFilter : IOperationFilter
{
    public const string ProblemContentType = "application/problem+json";

    private static readonly BindingSource[] ValidatedSources =
        [BindingSource.Body, BindingSource.Form, BindingSource.FormFile, BindingSource.Query];

    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var api = context.ApiDescription;
        var metadata = api.ActionDescriptor.EndpointMetadata;
        operation.Responses ??= new OpenApiResponses();

        if (api.ParameterDescriptions.Any(parameter => ValidatedSources.Contains(parameter.Source)))
        {
            AddProblem(operation, context, StatusCodes.Status400BadRequest, "The request is not valid.");
        }

        if (EndpointAuthorization.RequiresAuthorization(api))
        {
            AddProblem(operation, context, StatusCodes.Status401Unauthorized, "Authentication is missing or no longer valid.");
            AddProblem(operation, context, StatusCodes.Status403Forbidden, "The caller is not allowed to do this.");
        }

        if (metadata.OfType<EnableRateLimitingAttribute>().Any())
        {
            var response = AddProblem(
                operation, context, StatusCodes.Status429TooManyRequests, "Too many requests; wait for Retry-After seconds.");

            if (response is not null)
            {
                response.Headers = new Dictionary<string, IOpenApiHeader>
                {
                    ["Retry-After"] = new OpenApiHeader
                    {
                        Description = "Seconds to wait before trying again.",
                        Schema = new OpenApiSchema { Type = JsonSchemaType.Integer }
                    }
                };
            }
        }

        foreach (var (status, response) in operation.Responses)
        {
            if (status.StartsWith('4') || status.StartsWith('5'))
            {
                UseProblemContent(response, context);
            }
        }
    }

    private static OpenApiResponse? AddProblem(
        OpenApiOperation operation, OperationFilterContext context, int status, string description)
    {
        var key = status.ToString(System.Globalization.CultureInfo.InvariantCulture);

        if (operation.Responses!.ContainsKey(key))
        {
            return null;
        }

        var response = new OpenApiResponse { Description = description };
        operation.Responses[key] = response;
        return response;
    }

    private static void UseProblemContent(IOpenApiResponse response, OperationFilterContext context)
    {
        if (response is not OpenApiResponse editable)
        {
            return;
        }

        editable.Content = new Dictionary<string, IOpenApiMediaType>
        {
            [ProblemContentType] = new OpenApiMediaType
            {
                Schema = context.SchemaGenerator.GenerateSchema(typeof(ProblemDetails), context.SchemaRepository)
            }
        };
    }
}
