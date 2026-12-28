using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using IdentityHub.Application.Abstractions;
using IdentityHub.Infrastructure.Services;
using IdentityHub.Infrastructure.Settings;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace IdentityHub.Tests;

public class TokenServiceTests
{
    private static readonly JwtSettings Settings = new()
    {
        Issuer = "IdentityHub",
        Audience = "IdentityHub.Client",
        Key = "IdentityHub-Test-Key-0123456789-0123456789-0123456789"
    };

    private readonly TokenService service = new(Options.Create(Settings));

    private static ClaimsPrincipal Validate(string token)
    {
        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
        return handler.ValidateToken(token, JwtTokenRules.CreateValidationParameters(Settings), out _);
    }

    private static string CreateToken(IEnumerable<Claim> claims, DateTime notBefore, DateTime expires, string key)
    {
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)) { KeyId = Settings.KeyId }, SecurityAlgorithms.HmacSha256);

        return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
            Settings.Issuer, Settings.Audience, claims, notBefore, expires, credentials));
    }

    [Fact]
    public void ChallengeToken_ValidatesAsChallenge()
    {
        var token = service.CreateChallengeToken("user-1", 3);

        Assert.Equal(new ChallengeTokenPayload("user-1", 3), service.ValidateChallengeToken(token));
    }

    [Fact]
    public void ChallengeToken_HasNoRolesAndExpiresInFiveMinutes()
    {
        var token = new JwtSecurityTokenHandler().ReadJwtToken(service.CreateChallengeToken("user-1", 3));

        Assert.DoesNotContain(token.Claims, claim => claim.Type is "role" or "email" or "sid");
        Assert.Equal("3", token.Claims.Single(claim => claim.Type == "tv").Value);
        Assert.Equal("two_factor", token.Claims.Single(claim => claim.Type == "purpose").Value);
        Assert.InRange(token.ValidTo - DateTime.UtcNow, TimeSpan.FromMinutes(4), TimeSpan.FromMinutes(5));
    }

    [Fact]
    public void ChallengeToken_IsNotAcceptedAsAccessToken()
    {
        var principal = Validate(service.CreateChallengeToken("user-1", 3));

        Assert.False(JwtTokenRules.IsAccessToken(principal));
    }

    [Fact]
    public void AccessToken_IsAcceptedAsAccessTokenButNotAsChallenge()
    {
        var access = service.CreateAccessToken(TestData.User(), Guid.NewGuid()).Token;

        Assert.True(JwtTokenRules.IsAccessToken(Validate(access)));
        Assert.Null(service.ValidateChallengeToken(access));
    }

    [Fact]
    public void AccessToken_CarriesTheSessionAndTheTokenVersion()
    {
        var sessionId = Guid.NewGuid();
        var access = service.CreateAccessToken(TestData.User() with { TokenVersion = 7 }, sessionId).Token;
        var claims = new JwtSecurityTokenHandler().ReadJwtToken(access).Claims.ToList();

        Assert.Equal("7", claims.Single(claim => claim.Type == "tv").Value);
        Assert.Equal(sessionId.ToString(), claims.Single(claim => claim.Type == "sid").Value);
    }

    [Fact]
    public void TamperedChallenge_IsRejected()
    {
        var token = service.CreateChallengeToken("user-1", 3);
        var tampered = token[..^4] + (token.EndsWith("AAAA") ? "BBBB" : "AAAA");

        Assert.Null(service.ValidateChallengeToken(tampered));
        Assert.Null(service.ValidateChallengeToken("not-a-jwt"));
    }

    [Fact]
    public void ChallengeWithATamperedTokenVersion_IsRejected()
    {
        var token = service.CreateChallengeToken("user-1", 3);

        Assert.NotNull(service.ValidateChallengeToken(TestTokens.WithPayload(token, _ => { })));
        Assert.Null(service.ValidateChallengeToken(TestTokens.WithPayload(token, payload => payload["tv"] = 4)));
        Assert.Null(service.ValidateChallengeToken(TestTokens.WithPayload(token, payload => payload.Remove("tv"))));
    }

    [Theory]
    [InlineData("3", true)]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("-3", false)]
    [InlineData("3.0", false)]
    [InlineData("abc", false)]
    [InlineData("99999999999", false)]
    public void SignedChallenge_NeedsAValidTokenVersion(string? tokenVersion, bool valid)
    {
        List<Claim> claims = [new Claim("sub", "user-1"), new Claim("purpose", "two_factor")];

        if (tokenVersion is not null)
        {
            claims.Add(new Claim("tv", tokenVersion));
        }

        var token = CreateToken(claims, DateTime.UtcNow, DateTime.UtcNow.AddMinutes(5), Settings.Key);

        Assert.Equal(valid ? new ChallengeTokenPayload("user-1", 3) : null, service.ValidateChallengeToken(token));
    }

    [Theory]
    [InlineData(SecurityAlgorithms.HmacSha256, "k1", true)]
    [InlineData(SecurityAlgorithms.HmacSha256, null, false)]
    [InlineData(SecurityAlgorithms.HmacSha256, "k9", false)]
    [InlineData(SecurityAlgorithms.HmacSha512, "k1", false)]
    [InlineData(SecurityAlgorithms.None, "k1", false)]
    public void Challenge_FollowsTheSameAlgorithmAndKeyIdRules(string algorithm, string? keyId, bool valid)
    {
        var settings = Rotated("k1", TestSecrets.NewJwtKey() + TestSecrets.NewJwtKey());
        var signer = new TokenService(Options.Create(settings));
        var token = TestTokens.Forge(signer.CreateChallengeToken("user-1", 3), algorithm, keyId, settings.Key);

        Assert.Equal(valid, signer.ValidateChallengeToken(token) is not null);
    }

    [Fact]
    public void ChallengeSignedWithAnotherKey_IsRejected()
    {
        var token = CreateToken(
            [new Claim("sub", "user-1"), new Claim("purpose", "two_factor"), new Claim("tv", "3")],
            DateTime.UtcNow, DateTime.UtcNow.AddMinutes(5), "Another-Key-0123456789-0123456789-0123456789");

        Assert.Null(service.ValidateChallengeToken(token));
    }

    private static JwtSettings Rotated(string keyId, string key, params (string KeyId, string Key)[] previous) => new()
    {
        Issuer = Settings.Issuer,
        Audience = Settings.Audience,
        Key = key,
        KeyId = keyId,
        PreviousKeys = previous.Select(item => new KeySettings { KeyId = item.KeyId, Key = item.Key }).ToList()
    };

    private static bool IsValid(string token, JwtSettings settings)
    {
        try
        {
            new JwtSecurityTokenHandler().ValidateToken(token, JwtTokenRules.CreateValidationParameters(settings), out _);
            return true;
        }
        catch (SecurityTokenException)
        {
            return false;
        }
    }

    private static string SignedWith(string key, string? keyId)
    {
        var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)) { KeyId = keyId };

        return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
            Settings.Issuer, Settings.Audience, [new Claim("sub", "user-1")], DateTime.UtcNow, DateTime.UtcNow.AddMinutes(5),
            new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256)));
    }

    [Fact]
    public void NewTokens_CarryTheActiveKeyId()
    {
        var rotated = new TokenService(Options.Create(Rotated("k2", TestSecrets.NewJwtKey(), ("k1", Settings.Key))));

        foreach (var token in new[]
                 {
                     rotated.CreateAccessToken(TestData.User(), Guid.NewGuid()).Token, rotated.CreateChallengeToken("user-1", 3)
                 })
        {
            Assert.Equal("k2", new JwtSecurityTokenHandler().ReadJwtToken(token).Header.Kid);
        }
    }

    [Fact]
    public void PreviousKey_ValidatesUntilItIsRemoved()
    {
        var newKey = TestSecrets.NewJwtKey();
        var during = Rotated("k2", newKey, ("k1", Settings.Key));
        var after = Rotated("k2", newKey);
        var access = service.CreateAccessToken(TestData.User(), Guid.NewGuid()).Token;
        var challenge = service.CreateChallengeToken("user-1", 3);

        Assert.True(IsValid(access, during));
        Assert.Equal(new ChallengeTokenPayload("user-1", 3), new TokenService(Options.Create(during)).ValidateChallengeToken(challenge));
        Assert.False(IsValid(access, after));
        Assert.Null(new TokenService(Options.Create(after)).ValidateChallengeToken(challenge));
    }

    [Fact]
    public void KeyId_SelectsTheOnlyKeyThatMayValidate()
    {
        var newKey = TestSecrets.NewJwtKey();
        var settings = Rotated("k2", newKey, ("k1", Settings.Key));

        Assert.True(IsValid(SignedWith(newKey, "k2"), settings));
        Assert.False(IsValid(SignedWith(newKey, "k9"), settings));
        Assert.False(IsValid(SignedWith(newKey, "k1"), settings));
        Assert.False(IsValid(SignedWith(TestSecrets.NewJwtKey(), "k2"), settings));
    }

    [Fact]
    public void TokenWithoutKeyId_IsRejectedEvenWithAValidKey()
    {
        var newKey = TestSecrets.NewJwtKey();
        var settings = Rotated("k2", newKey, ("k1", Settings.Key));

        Assert.True(IsValid(SignedWith(newKey, "k2"), settings));
        Assert.True(IsValid(SignedWith(Settings.Key, "k1"), settings));
        Assert.False(IsValid(SignedWith(newKey, null), settings));
        Assert.False(IsValid(SignedWith(Settings.Key, null), settings));
        Assert.False(IsValid(SignedWith(TestSecrets.NewJwtKey(), null), settings));
    }

    [Fact]
    public void ExpiredChallenge_IsRejected()
    {
        var token = CreateToken(
            [new Claim("sub", "user-1"), new Claim("purpose", "two_factor"), new Claim("tv", "3")],
            DateTime.UtcNow.AddMinutes(-10), DateTime.UtcNow.AddMinutes(-5), Settings.Key);

        Assert.Null(service.ValidateChallengeToken(token));
    }
}
