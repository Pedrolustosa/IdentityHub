using Microsoft.AspNetCore.Authentication.JwtBearer;

namespace IdentityHub.Api.Authentication;

public static class ApiKeyAuthenticationDefaults
{
    public const string Scheme = "ApiKey";
    public const string JwtOrApiKeyScheme = "JwtOrApiKey";
    public const string JwtOnly = JwtBearerDefaults.AuthenticationScheme;
    public const string HeaderName = "X-Api-Key";
    public const string AuthMethodClaim = "auth_method";
    public const string AuthMethodValue = "api_key";
    public const string ApiKeyIdClaim = "api_key_id";
    public const string ScopeClaim = "api_key_scope";
}
