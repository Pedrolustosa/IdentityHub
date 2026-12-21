using IdentityHub.Application.Common;
using IdentityHub.Application.Telemetry;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace IdentityHub.Api.Security;

public sealed class CookieCsrfGuardAttribute() : TypeFilterAttribute(typeof(CookieCsrfGuard));

public sealed class CookieCsrfGuard(
    IConfiguration configuration,
    ProblemDetailsFactory problems,
    IAuthMetrics metrics,
    ILogger<CookieCsrfGuard> logger) : IAsyncResourceFilter
{
    public const string HeaderName = "X-IdentityHub-Client";
    public const string HeaderValue = "web";
    public const string RejectedEvent = "REFRESH_CSRF_REJECTED";
    public const string ClientHeaderRule = "client_header";
    public const string FetchSiteRule = "sec_fetch_site";
    public const string OriginRule = "origin";

    public Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        var rule = Violation(context.HttpContext.Request, AllowedOrigins(configuration));

        if (rule is null)
        {
            return next();
        }

        logger.LogWarning("{SecurityEvent} rule={CsrfRule}", RejectedEvent, rule);
        metrics.RefreshCompleted(RefreshOutcome.CsrfRejected);

        var problem = problems.CreateProblemDetails(
            context.HttpContext,
            StatusCodes.Status403Forbidden,
            "Forbidden",
            detail: "The request could not be completed.");
        problem.Extensions["code"] = ErrorCodes.CsrfRejected;

        context.Result = new ObjectResult(problem)
        {
            StatusCode = StatusCodes.Status403Forbidden,
            ContentTypes = { "application/problem+json" }
        };

        return Task.CompletedTask;
    }

    public static string? Violation(HttpRequest request, IReadOnlyCollection<string> allowedOrigins)
    {
        if (!string.Equals(request.Headers[HeaderName].ToString(), HeaderValue, StringComparison.Ordinal))
        {
            return ClientHeaderRule;
        }

        if (string.Equals(request.Headers["Sec-Fetch-Site"].ToString(), "cross-site", StringComparison.OrdinalIgnoreCase))
        {
            return FetchSiteRule;
        }

        var origin = request.Headers.Origin.ToString();

        if (origin.Length > 0 && !IsAllowedOrigin(origin, request, allowedOrigins))
        {
            return OriginRule;
        }

        return null;
    }

    public static IReadOnlyCollection<string> AllowedOrigins(IConfiguration configuration) =>
        configuration.GetSection("Cors:Origins").GetChildren()
            .Select(item => item.Value)
            .OfType<string>()
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(Normalize)
            .ToList();

    private static bool IsAllowedOrigin(string origin, HttpRequest request, IReadOnlyCollection<string> allowedOrigins)
    {
        var normalized = Normalize(origin);
        var own = Normalize($"{request.Scheme}://{request.Host.Value}");

        return string.Equals(normalized, own, StringComparison.OrdinalIgnoreCase)
            || allowedOrigins.Contains(normalized, StringComparer.OrdinalIgnoreCase);
    }

    private static string Normalize(string origin) => origin.Trim().TrimEnd('/');
}
