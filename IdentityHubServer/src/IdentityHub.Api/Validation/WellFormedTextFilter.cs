using System.Reflection;
using IdentityHub.Application.Common;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace IdentityHub.Api.Validation;

public sealed class WellFormedTextFilter(ProblemDetailsFactory problemDetails) : IAsyncActionFilter
{
    private const string RequestNamespace = "IdentityHub.Application.Requests";

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        foreach (var argument in context.ActionArguments.Values)
        {
            if (!IsWellFormed(argument))
            {
                var problem = problemDetails.CreateProblemDetails(
                    context.HttpContext,
                    StatusCodes.Status400BadRequest,
                    "Validation error",
                    detail: "The request contains invalid or malformed text.");

                problem.Extensions["code"] = ErrorCodes.InvalidRequest;

                context.Result = new ObjectResult(problem)
                {
                    StatusCode = StatusCodes.Status400BadRequest,
                    ContentTypes = { "application/problem+json" }
                };

                return;
            }
        }

        await next();
    }

    private static bool IsWellFormed(object? value)
    {
        switch (value)
        {
            case null:
                return true;
            case string text:
                return UnicodeText.IsWellFormed(text);
            case IEnumerable<string?> strings:
                return strings.All(UnicodeText.IsWellFormed);
        }

        var type = value.GetType();

        if (type.Namespace is null || !type.Namespace.StartsWith(RequestNamespace, StringComparison.Ordinal))
        {
            return true;
        }

        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetIndexParameters().Length != 0)
            {
                continue;
            }

            var member = property.GetValue(value);

            if (member is string or IEnumerable<string?> && !IsWellFormed(member))
            {
                return false;
            }
        }

        return true;
    }
}
