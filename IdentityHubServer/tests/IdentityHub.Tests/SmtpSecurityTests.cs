using IdentityHub.Api.Configuration;
using IdentityHub.Infrastructure.Email;
using IdentityHub.Infrastructure.Settings;
using MailKit.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;

namespace IdentityHub.Tests;

public class SmtpSecurityTests
{
    private static IConfiguration Configuration(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    private static Dictionary<string, string?> Production(string? mode, string port = "587")
    {
        var settings = TestSecrets.Settings("root", TestSecrets.NewPassword());
        settings["Jwt:Issuer"] = "IdentityHub";
        settings["Jwt:Audience"] = "IdentityHub.Client";
        settings["Jwt:AccessTokenMinutes"] = "15";

        foreach (var (key, value) in TestSecrets.ProductionSettings())
        {
            settings[key] = value;
        }

        settings["Email:Smtp:SecurityMode"] = mode;
        settings["Email:Port"] = port;

        return settings;
    }

    private static IReadOnlyList<string> Validate(Dictionary<string, string?> settings, bool production) =>
        StartupSecurityValidator.Validate(new StartupSecurityContext(
            Configuration(settings), !production, false, new PasswordOptions { RequireNonAlphanumeric = false }, null));

    [Theory]
    [InlineData(SmtpSecurityMode.StartTls, SecureSocketOptions.StartTls)]
    [InlineData(SmtpSecurityMode.SslOnConnect, SecureSocketOptions.SslOnConnect)]
    [InlineData(SmtpSecurityMode.None, SecureSocketOptions.None)]
    public void Resolver_MapsEachModeToTheStrictMailKitOption(SmtpSecurityMode mode, SecureSocketOptions expected)
    {
        Assert.Equal(expected, SmtpSecurityResolver.Resolve(mode));
        Assert.NotEqual(SecureSocketOptions.Auto, SmtpSecurityResolver.Resolve(mode));
    }

    [Fact]
    public void Resolver_RejectsAnUnknownMode()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SmtpSecurityResolver.Resolve((SmtpSecurityMode)42));
    }

    [Fact]
    public void Defaults_UseStartTls()
    {
        Assert.Equal(SmtpSecurityMode.StartTls, new EmailSettings().Smtp.SecurityMode);
    }

    [Fact]
    public void LegacyUseSsl_IsNoLongerRead()
    {
        var settings = Configuration(new() { ["Email:UseSsl"] = "false", ["Email:Host"] = "smtp.identityhub.test" })
            .GetSection("Email").Get<EmailSettings>()!;

        Assert.Equal(SmtpSecurityMode.StartTls, settings.Smtp.SecurityMode);
        Assert.DoesNotContain(typeof(EmailSettings).GetProperties(), property => property.Name == "UseSsl");
    }

    [Fact]
    public void ModeNone_IsRefusedOnlyOutsideDevelopment()
    {
        Assert.Equal(
            "Email:Smtp:SecurityMode cannot be None outside Development.",
            Assert.Single(Validate(Production("None"), production: true)));
        Assert.Empty(Validate(Production("None"), production: false));
        Assert.Empty(Validate(Production("SslOnConnect", "465"), production: true));
        Assert.Empty(Validate(Production(null), production: true));
    }

    [Theory]
    [InlineData("Auto")]
    [InlineData("2")]
    [InlineData("")]
    public void UnknownMode_IsRefusedInEveryEnvironment(string mode)
    {
        foreach (var production in new[] { false, true })
        {
            Assert.Equal(
                "Email:Smtp:SecurityMode must be StartTls, SslOnConnect or None.",
                Assert.Single(Validate(Production(mode), production)));
        }
    }

    [Theory]
    [InlineData("StartTls", "465", true)]
    [InlineData("SslOnConnect", "587", true)]
    [InlineData("SslOnConnect", "25", true)]
    [InlineData("StartTls", "587", false)]
    [InlineData("StartTls", "25", false)]
    [InlineData("SslOnConnect", "465", false)]
    [InlineData(null, "465", true)]
    public void PortAndModeMismatch_OnlyWarns(string? mode, string port, bool warns)
    {
        var settings = Production(mode, port);

        Assert.Empty(Validate(settings, production: true));
        Assert.Equal(
            warns,
            StartupWarnings.Collect(Configuration(settings), isDevelopment: false)
                .Contains(StartupWarnings.SmtpSecurityModePortMismatch));
        Assert.Empty(StartupWarnings.Collect(Configuration(settings), isDevelopment: true));
    }
}
