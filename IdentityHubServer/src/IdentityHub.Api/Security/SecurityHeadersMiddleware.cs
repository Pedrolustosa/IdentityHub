namespace IdentityHub.Api.Security;

public sealed class SecurityHeadersMiddleware(RequestDelegate next, IHostEnvironment environment)
{
    private const string ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'";
    private const string PermissionsPolicy =
        "accelerometer=(), autoplay=(), camera=(), display-capture=(), encrypted-media=(), fullscreen=(), geolocation=(), gyroscope=(), magnetometer=(), microphone=(), midi=(), payment=(), picture-in-picture=(), publickey-credentials-get=(), screen-wake-lock=(), sync-xhr=(), usb=(), web-share=(), xr-spatial-tracking=()";

    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            SetIfAbsent(headers, "X-Content-Type-Options", "nosniff");
            SetIfAbsent(headers, "Referrer-Policy", "no-referrer");
            SetIfAbsent(headers, "X-Frame-Options", "DENY");
            SetIfAbsent(headers, "Permissions-Policy", PermissionsPolicy);

            if (!ShouldSkipContentSecurityPolicy(context))
            {
                SetIfAbsent(headers, "Content-Security-Policy", ContentSecurityPolicy);
            }

            return Task.CompletedTask;
        });

        return next(context);
    }

    private bool ShouldSkipContentSecurityPolicy(HttpContext context) =>
        environment.IsDevelopment() && context.Request.Path.StartsWithSegments("/swagger");

    private static void SetIfAbsent(IHeaderDictionary headers, string name, string value)
    {
        if (!headers.ContainsKey(name))
        {
            headers[name] = value;
        }
    }
}
