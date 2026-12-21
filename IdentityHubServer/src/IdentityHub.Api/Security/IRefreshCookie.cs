namespace IdentityHub.Api.Security;

public interface IRefreshCookie
{
    string? Read(HttpContext context);

    void Write(HttpContext context, string token, DateTime expiresAt);

    void Clear(HttpContext context);
}
