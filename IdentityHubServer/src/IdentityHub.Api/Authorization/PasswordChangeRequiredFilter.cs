using IdentityHub.Application.Common;
using IdentityHub.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace IdentityHub.Api.Authorization;

public sealed class PasswordChangeRequiredFilter(ProblemDetailsFactory problemDetails) : IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        if (!JwtTokenRules.IsPasswordChangePending(context.HttpContext.User)
            || context.ActionDescriptor.EndpointMetadata.Any(
                item => item is AllowPasswordChangePendingAttribute or IAllowAnonymous))
        {
            return;
        }

        var problem = problemDetails.CreateProblemDetails(
            context.HttpContext,
            StatusCodes.Status403Forbidden,
            "Forbidden",
            detail: "You must change your password before continuing.");

        problem.Extensions["code"] = ErrorCodes.PasswordChangeRequired;

        context.Result = new ObjectResult(problem)
        {
            StatusCode = StatusCodes.Status403Forbidden,
            ContentTypes = { "application/problem+json" }
        };
    }
}
