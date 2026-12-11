using System.Security.Claims;
using System.Text;
using IdentityHub.Infrastructure.Settings;
using Microsoft.IdentityModel.Tokens;

namespace IdentityHub.Infrastructure.Services;

public static class JwtTokenRules
{
    public const string PurposeClaim = "purpose";
    public const string TwoFactorPurpose = "two_factor";

    public static TokenValidationParameters CreateValidationParameters(JwtSettings settings)
    {
        return new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = settings.Issuer,
            ValidAudience = settings.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.Key)),
            NameClaimType = "name",
            RoleClaimType = "role",
            ClockSkew = TimeSpan.Zero
        };
    }

    public static bool IsAccessToken(ClaimsPrincipal principal)
    {
        return !principal.HasClaim(claim => claim.Type == PurposeClaim);
    }
}
