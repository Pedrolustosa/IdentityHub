using System.Security.Claims;
using System.Text;
using IdentityHub.Infrastructure.Settings;
using Microsoft.IdentityModel.Tokens;

namespace IdentityHub.Infrastructure.Services;

public static class JwtTokenRules
{
    public const string PurposeClaim = "purpose";
    public const string TwoFactorPurpose = "two_factor";
    public const string TokenVersionClaim = "tv";
    public const string PasswordChangeClaim = "pwd_change";
    public const string PasswordChangeValue = "true";

    public static SigningCredentials CreateSigningCredentials(JwtSettings settings)
    {
        return new SigningCredentials(CreateKey(settings.KeyId, settings.Key), SecurityAlgorithms.HmacSha256);
    }

    public static TokenValidationParameters CreateValidationParameters(JwtSettings settings)
    {
        SecurityKey[] keys =
        [
            CreateKey(settings.KeyId, settings.Key),
            .. settings.PreviousKeys.Select(previous => CreateKey(previous.KeyId, previous.Key))
        ];

        return new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = settings.Issuer,
            ValidAudience = settings.Audience,
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            TryAllIssuerSigningKeys = false,
            IssuerSigningKeyResolver = (_, _, keyId, _) =>
                string.IsNullOrEmpty(keyId) ? [] : keys.Where(key => key.KeyId == keyId),
            NameClaimType = "name",
            RoleClaimType = "role",
            ClockSkew = TimeSpan.Zero
        };
    }

    public static bool IsPasswordChangePending(ClaimsPrincipal principal)
    {
        return principal.HasClaim(PasswordChangeClaim, PasswordChangeValue);
    }

    public static bool IsAccessToken(ClaimsPrincipal principal)
    {
        return !principal.HasClaim(claim => claim.Type == PurposeClaim);
    }

    private static SymmetricSecurityKey CreateKey(string keyId, string key)
    {
        return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)) { KeyId = keyId };
    }
}
