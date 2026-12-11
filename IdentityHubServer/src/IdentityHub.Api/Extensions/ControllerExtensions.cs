using System.Security.Claims;
using IdentityHub.Application.Common;
using IdentityHub.Domain.Constants;
using Microsoft.AspNetCore.Mvc;

namespace IdentityHub.Api.Extensions;

public static class ControllerExtensions
{
    public static string GetUserId(this ClaimsPrincipal user)
    {
        return user.FindFirst("sub")?.Value ?? string.Empty;
    }

    public static IReadOnlyList<string> GetRoles(this ClaimsPrincipal user)
    {
        return user.FindAll("role").Select(claim => claim.Value).ToList();
    }

    public static bool IsAdmin(this ClaimsPrincipal user)
    {
        return user.GetRoles().Any(role => string.Equals(role, Roles.Admin, StringComparison.OrdinalIgnoreCase));
    }

    public static Guid? GetSessionId(this ClaimsPrincipal user)
    {
        return Guid.TryParse(user.FindFirst("sid")?.Value, out var sessionId) ? sessionId : null;
    }

    public static string GetUserAgent(this ControllerBase controller)
    {
        return controller.Request.Headers.UserAgent.ToString();
    }

    public static string? GetIpAddress(this ControllerBase controller)
    {
        return controller.HttpContext.Connection.RemoteIpAddress?.ToString();
    }

    public static IActionResult ToProblem(this ControllerBase controller, Result result)
    {
        var (status, title) = result.Kind switch
        {
            ErrorKind.Validation => (StatusCodes.Status400BadRequest, "Validation error"),
            ErrorKind.Unauthorized => (StatusCodes.Status401Unauthorized, "Unauthorized"),
            ErrorKind.Forbidden => (StatusCodes.Status403Forbidden, "Forbidden"),
            ErrorKind.NotFound => (StatusCodes.Status404NotFound, "Not found"),
            ErrorKind.Conflict => (StatusCodes.Status409Conflict, "Conflict"),
            ErrorKind.Unavailable => (StatusCodes.Status503ServiceUnavailable, "Service unavailable"),
            ErrorKind.BadGateway => (StatusCodes.Status502BadGateway, "Bad gateway"),
            _ => (StatusCodes.Status500InternalServerError, "Error")
        };

        var problem = controller.Problem(detail: result.Error, statusCode: status, title: title);

        if (result.Code is not null && problem.Value is ProblemDetails details)
        {
            details.Extensions["code"] = result.Code;
        }

        return problem;
    }
}
