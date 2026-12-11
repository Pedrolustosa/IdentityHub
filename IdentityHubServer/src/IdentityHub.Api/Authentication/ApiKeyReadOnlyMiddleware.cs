using IdentityHub.Application.Common;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Api.Authentication;

public class ApiKeyReadOnlyMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, IProblemDetailsService problemDetails)
    {
        if (IsReadOnlyApiKey(context) && !IsSafeMethod(context.Request.Method))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;

            await problemDetails.WriteAsync(new ProblemDetailsContext
            {
                HttpContext = context,
                ProblemDetails =
                {
                    Status = StatusCodes.Status403Forbidden,
                    Title = "Forbidden",
                    Detail = "This API key is read-only.",
                    Extensions = { ["code"] = ErrorCodes.ApiKeyReadOnly }
                }
            });

            return;
        }

        await next(context);
    }

    private static bool IsReadOnlyApiKey(HttpContext context)
    {
        var user = context.User;

        return user.FindFirst(ApiKeyAuthenticationDefaults.AuthMethodClaim)?.Value == ApiKeyAuthenticationDefaults.AuthMethodValue
            && user.FindFirst(ApiKeyAuthenticationDefaults.ScopeClaim)?.Value != nameof(ApiKeyScope.FullAccess);
    }

    private static bool IsSafeMethod(string method)
    {
        return HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method);
    }
}
