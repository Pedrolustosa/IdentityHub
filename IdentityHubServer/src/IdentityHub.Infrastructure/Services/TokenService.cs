using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Entities;
using IdentityHub.Domain.Security;
using IdentityHub.Infrastructure.Settings;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace IdentityHub.Infrastructure.Services;

public class TokenService(IOptions<JwtSettings> options) : ITokenService
{
    public static readonly TimeSpan ChallengeLifetime = TimeSpan.FromMinutes(5);

    private readonly JwtSettings settings = options.Value;

    public AccessTokenResult CreateAccessToken(UserDto user, Guid sessionId)
    {
        var expiresAt = DateTime.UtcNow.AddMinutes(settings.AccessTokenMinutes);

        var claims = new List<Claim>
        {
            new("sub", user.Id),
            new("email", user.Email),
            new("name", user.FullName),
            new("sid", sessionId.ToString()),
            TokenVersionClaim(user.TokenVersion),
            new("jti", Guid.NewGuid().ToString())
        };

        claims.AddRange(user.Roles.Select(role => new Claim("role", role)));

        if (user.MustChangePassword)
        {
            claims.Add(new Claim(JwtTokenRules.PasswordChangeClaim, JwtTokenRules.PasswordChangeValue));
        }

        var token = new JwtSecurityToken(
            issuer: settings.Issuer,
            audience: settings.Audience,
            claims: claims,
            expires: expiresAt,
            signingCredentials: JwtTokenRules.CreateSigningCredentials(settings));

        return new AccessTokenResult(new JwtSecurityTokenHandler().WriteToken(token), expiresAt);
    }

    public string CreateChallengeToken(string userId, int tokenVersion)
    {
        var claims = new List<Claim>
        {
            new("sub", userId),
            new(JwtTokenRules.PurposeClaim, JwtTokenRules.TwoFactorPurpose),
            TokenVersionClaim(tokenVersion),
            new("jti", Guid.NewGuid().ToString())
        };

        var token = new JwtSecurityToken(
            issuer: settings.Issuer,
            audience: settings.Audience,
            claims: claims,
            expires: DateTime.UtcNow.Add(ChallengeLifetime),
            signingCredentials: JwtTokenRules.CreateSigningCredentials(settings));

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public ChallengeTokenPayload? ValidateChallengeToken(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        try
        {
            var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
            var principal = handler.ValidateToken(token, JwtTokenRules.CreateValidationParameters(settings), out _);

            if (principal.FindFirst(JwtTokenRules.PurposeClaim)?.Value != JwtTokenRules.TwoFactorPurpose)
            {
                return null;
            }

            return principal.FindFirst("sub")?.Value is { } userId
                && int.TryParse(
                    principal.FindFirst(JwtTokenRules.TokenVersionClaim)?.Value,
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out var tokenVersion)
                ? new ChallengeTokenPayload(userId, tokenVersion)
                : null;
        }
        catch (Exception exception) when (exception is SecurityTokenException or ArgumentException)
        {
            return null;
        }
    }

    public IssuedRefreshToken CreateRefreshToken(string userId)
    {
        var plaintext = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
        var now = DateTime.UtcNow;
        var entity = RefreshToken.Issue(
            Guid.NewGuid(), userId, RefreshTokenHasher.Hash(plaintext), now, now.AddDays(settings.RefreshTokenDays));

        return new IssuedRefreshToken(entity, plaintext);
    }

    private static Claim TokenVersionClaim(int tokenVersion) =>
        new(
            JwtTokenRules.TokenVersionClaim,
            tokenVersion.ToString(CultureInfo.InvariantCulture),
            ClaimValueTypes.Integer32);
}
