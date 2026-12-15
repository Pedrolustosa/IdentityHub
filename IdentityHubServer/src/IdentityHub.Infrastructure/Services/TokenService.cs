using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Entities;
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
            new(
                JwtTokenRules.TokenVersionClaim,
                user.TokenVersion.ToString(CultureInfo.InvariantCulture),
                ClaimValueTypes.Integer32),
            new("jti", Guid.NewGuid().ToString())
        };

        claims.AddRange(user.Roles.Select(role => new Claim("role", role)));

        if (user.MustChangePassword)
        {
            claims.Add(new Claim(JwtTokenRules.PasswordChangeClaim, JwtTokenRules.PasswordChangeValue));
        }

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.Key));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: settings.Issuer,
            audience: settings.Audience,
            claims: claims,
            expires: expiresAt,
            signingCredentials: credentials);

        return new AccessTokenResult(new JwtSecurityTokenHandler().WriteToken(token), expiresAt);
    }

    public string CreateChallengeToken(string userId)
    {
        var claims = new List<Claim>
        {
            new("sub", userId),
            new(JwtTokenRules.PurposeClaim, JwtTokenRules.TwoFactorPurpose),
            new("jti", Guid.NewGuid().ToString())
        };

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.Key));

        var token = new JwtSecurityToken(
            issuer: settings.Issuer,
            audience: settings.Audience,
            claims: claims,
            expires: DateTime.UtcNow.Add(ChallengeLifetime),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public string? ValidateChallengeToken(string token)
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

            return principal.FindFirst("sub")?.Value;
        }
        catch (Exception exception) when (exception is SecurityTokenException or ArgumentException)
        {
            return null;
        }
    }

    public RefreshToken CreateRefreshToken(string userId)
    {
        return new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64)),
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddDays(settings.RefreshTokenDays)
        };
    }
}
