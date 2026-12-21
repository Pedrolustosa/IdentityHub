using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace IdentityHub.Api.Security;

public sealed class RefreshCookie(IOptions<RefreshCookieOptions> options) : IRefreshCookie
{
    public string? Read(HttpContext context)
    {
        var value = context.Request.Cookies[NameFor(context)];

        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    public void Write(HttpContext context, string token, DateTime expiresAt)
    {
        var cookie = Attributes(context);
        cookie.Expires = new DateTimeOffset(DateTime.SpecifyKind(expiresAt, DateTimeKind.Utc));

        context.Response.Cookies.Append(NameFor(context), token, cookie);
        NoStore(context);
    }

    public void Clear(HttpContext context)
    {
        context.Response.Cookies.Delete(NameFor(context), Attributes(context));
        NoStore(context);
    }

    public static void NoStore(HttpContext context)
    {
        context.Response.Headers[HeaderNames.CacheControl] = "no-store";
        context.Response.Headers[HeaderNames.Pragma] = "no-cache";
    }

    public string NameFor(HttpContext context)
    {
        var name = options.Value.Name;

        if (!string.IsNullOrWhiteSpace(name))
        {
            return name;
        }

        return IsSecure(context) ? RefreshCookieOptions.SecureName : RefreshCookieOptions.InsecureName;
    }

    public string PathFor(HttpContext context)
    {
        var path = options.Value.Path;

        return string.IsNullOrWhiteSpace(path)
            ? context.Request.PathBase.Add(RefreshCookieOptions.AuthPath).Value!
            : path;
    }

    private bool IsSecure(HttpContext context) =>
        options.Value.Secure == RefreshCookieSecurePolicy.Always || context.Request.IsHttps;

    private CookieOptions Attributes(HttpContext context) => new()
    {
        HttpOnly = true,
        Secure = IsSecure(context),
        SameSite = options.Value.SameSite,
        Path = PathFor(context),
        IsEssential = true
    };
}
