using System.Security.Cryptography;
using IdentityHub.Infrastructure.Identity;
using IdentityHub.Infrastructure.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace IdentityHub.Tests;

public class TotpValidatorTests
{
    private const string RfcKey = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";

    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_015);

    private static readonly long CurrentStep = Now.ToUnixTimeSeconds() / TotpValidator.StepSeconds;

    [Theory]
    [InlineData(59, "94287082")]
    [InlineData(1_111_111_109, "07081804")]
    [InlineData(1_111_111_111, "14050471")]
    [InlineData(1_234_567_890, "89005924")]
    [InlineData(2_000_000_000, "69279037")]
    [InlineData(20_000_000_000, "65353130")]
    public void Rfc6238Sha1Vectors_MatchTheirStep(long seconds, string expected)
    {
        var moment = DateTimeOffset.FromUnixTimeSeconds(seconds);

        Assert.Equal(seconds / 30, TotpValidator.FindStep(RfcKey, expected[^6..], moment));
    }

    [Theory]
    [InlineData(-2, false)]
    [InlineData(-1, true)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public void Window_IsOneStepToEachSide(int offset, bool accepted)
    {
        var code = AuditEndpointTests.Totp(RfcKey, Now.AddSeconds(30 * offset));

        Assert.Equal(accepted ? CurrentStep + offset : null, TotpValidator.FindStep(RfcKey, code, Now));
    }

    [Theory]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("12345a")]
    [InlineData("-12345")]
    [InlineData("\u0661\u0662\u0663\u0664\u0665\u0666")]
    public void MalformedCode_NeverMatches(string code) => Assert.Null(TotpValidator.FindStep(RfcKey, code, Now));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("A")]
    [InlineData("GEZDGNBV1Y3TQOJQ")]
    [InlineData("enc:v1:abc")]
    public void UnusableKey_NeverMatches(string? key)
    {
        var code = AuditEndpointTests.Totp(RfcKey, Now);

        Assert.Null(TotpValidator.FindStep(key, code, Now));
    }

    [Fact]
    public void Key_IgnoresCaseAndPadding()
    {
        var code = AuditEndpointTests.Totp(RfcKey, Now);

        Assert.Equal(CurrentStep, TotpValidator.FindStep(RfcKey.ToLowerInvariant() + "====", code, Now));
    }

    [Fact]
    public async Task Validator_AgreesWithTheIdentityProvider()
    {
        using var factory = new ApiTestFactory();
        using var scope = factory.Services.CreateScope();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = (await manager.FindByEmailAsync(TestSecrets.AdminEmail))!;

        for (var round = 0; round < 40; round++)
        {
            await manager.ResetAuthenticatorKeyAsync(user);
            var key = (await manager.GetAuthenticatorKeyAsync(user))!;
            var offset = (round % 3) - 1;
            var valid = AuditEndpointTests.Totp(key, offset);
            var other = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6");

            Assert.True(await VerifyAsync(valid));
            Assert.NotNull(FindNear(key, valid));
            Assert.Equal(await VerifyAsync(other), FindNear(key, other) is not null);
        }

        Task<bool> VerifyAsync(string code) =>
            manager.VerifyTwoFactorTokenAsync(user, manager.Options.Tokens.AuthenticatorTokenProvider, code);

        static long? FindNear(string key, string code)
        {
            var now = DateTimeOffset.UtcNow;

            return TotpValidator.FindStep(key, code, now.AddSeconds(-30))
                ?? TotpValidator.FindStep(key, code, now.AddSeconds(30));
        }
    }
}
