using System.Text.Json;
using IdentityHub.Api.Configuration;
using IdentityHub.Api.Security;
using IdentityHub.Application.Responses;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace IdentityHub.Tests;

public class RefreshCookieConfigurationTests
{
    private const string Section = RefreshCookieOptions.SectionName;

    private static Dictionary<string, string?> Production()
    {
        var settings = TestSecrets.Settings("root", TestSecrets.NewPassword());
        settings["Jwt:Issuer"] = "IdentityHub";
        settings["Jwt:Audience"] = "IdentityHub.Client";
        settings["Jwt:AccessTokenMinutes"] = "15";
        settings["Oidc:Issuer"] = "https://localhost:5001";

        foreach (var (key, value) in TestSecrets.ProductionSettings())
        {
            settings[key] = value;
        }

        return settings;
    }

    private static IReadOnlyList<string> Validate(Dictionary<string, string?> settings, bool production = true) =>
        StartupSecurityValidator.Validate(new StartupSecurityContext(
            new ConfigurationBuilder().AddInMemoryCollection(settings).Build(),
            !production,
            false,
            new PasswordOptions { RequiredLength = 8, RequireNonAlphanumeric = false }));

    private static IReadOnlyList<string> Problems(Dictionary<string, string?> settings, bool production = true) =>
        Validate(settings, production).Where(problem => problem.Contains(Section, StringComparison.Ordinal)).ToList();

    [Fact]
    public void Defaults_AreValidInProduction()
    {
        Assert.Empty(Validate(Production()));
    }

    [Fact]
    public void SameAsRequest_IsRejectedOutsideDevelopment()
    {
        var settings = Production();
        settings[$"{Section}:Secure"] = "SameAsRequest";

        Assert.Contains(Problems(settings), problem => problem.Contains("Secure must be Always", StringComparison.Ordinal));
        Assert.Empty(Problems(settings, production: false));
    }

    [Fact]
    public void SameSiteNone_WithoutTheCrossSiteOptIn_IsRejected()
    {
        var settings = Production();
        settings[$"{Section}:SameSite"] = "None";

        Assert.Contains(Problems(settings), problem => problem.Contains("AllowCrossSite=true", StringComparison.Ordinal));

        settings[$"{Section}:AllowCrossSite"] = "true";
        Assert.Empty(Problems(settings));
    }

    [Fact]
    public void SameSiteNone_RequiresHttpsOrigins()
    {
        var settings = Production();
        settings[$"{Section}:SameSite"] = "None";
        settings[$"{Section}:AllowCrossSite"] = "true";
        settings["Cors:Origins:1"] = "http://app.identityhub.test";

        Assert.Contains(Problems(settings), problem => problem.Contains("https", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("https://*.identityhub.test")]
    [InlineData("")]
    public void CorsOrigins_MustBeExplicitOutsideDevelopment(string origin)
    {
        var settings = Production();
        settings["Cors:Origins:0"] = origin;

        Assert.Contains(Validate(settings), problem => problem.StartsWith("Cors:Origins", StringComparison.Ordinal));
    }

    [Fact]
    public void Name_WithoutTheSecurePrefix_IsRejectedWhenAlwaysSecure()
    {
        var settings = Production();
        settings[$"{Section}:Name"] = "IdentityHub.Refresh";

        Assert.Contains(Problems(settings), problem => problem.Contains(RefreshCookieOptions.SecurePrefix, StringComparison.Ordinal));

        settings[$"{Section}:Name"] = "__Secure-Custom";
        Assert.Empty(Problems(settings));
    }

    [Theory]
    [InlineData("SameSite", "Sometimes")]
    [InlineData("SameSite", "Unspecified")]
    [InlineData("SameSite", "7")]
    [InlineData("Secure", "Never")]
    [InlineData("AllowCrossSite", "maybe")]
    [InlineData("Name", "__Secure-bad name;")]
    [InlineData("Path", "api/auth")]
    public void MalformedValues_AreRejectedInEveryEnvironment(string key, string value)
    {
        foreach (var production in new[] { true, false })
        {
            var settings = Production();
            settings[$"{Section}:{key}"] = value;

            var problem = Assert.Single(Problems(settings, production));
            Assert.DoesNotContain(value, problem, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void CrossSiteOptIn_RaisesAStartupWarning()
    {
        var settings = Production();
        settings[$"{Section}:SameSite"] = "None";
        settings[$"{Section}:AllowCrossSite"] = "true";
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();

        Assert.Contains(StartupWarnings.RefreshCookieCrossSite, StartupWarnings.Collect(configuration, false));
        Assert.DoesNotContain(StartupWarnings.RefreshCookieCrossSite, StartupWarnings.Collect(configuration, true));
        Assert.DoesNotContain(
            StartupWarnings.RefreshCookieCrossSite,
            StartupWarnings.Collect(new ConfigurationBuilder().AddInMemoryCollection(Production()).Build(), false));
    }

    private static RefreshCookie Cookie(RefreshCookieOptions? options = null) =>
        new(Options.Create(options ?? new RefreshCookieOptions()));

    private static DefaultHttpContext Context(string scheme = "https", string pathBase = "")
    {
        var context = new DefaultHttpContext();
        context.Request.Scheme = scheme;
        context.Request.Host = new HostString("id.identityhub.test");
        context.Request.PathBase = pathBase;
        return context;
    }

    private static string Header(HttpContext context) => context.Response.Headers.SetCookie.ToString();

    [Fact]
    public void Write_UsesThePathBaseAndStrictAttributes()
    {
        var context = Context(pathBase: "/identity");

        Cookie().Write(context, "value", new DateTime(2030, 1, 2, 3, 4, 5, DateTimeKind.Utc));
        var header = Header(context);

        Assert.StartsWith($"{RefreshCookieOptions.SecureName}=value;", header, StringComparison.Ordinal);
        Assert.Contains("path=/identity/api/auth", header, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("expires=Wed, 02 Jan 2030 03:04:05 GMT", header, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", header, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", header, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", header, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("domain", header, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("no-store", context.Response.Headers.CacheControl.ToString());
    }

    [Fact]
    public void Clear_RepeatsTheAttributesOfWrite()
    {
        var written = Context(pathBase: "/identity");
        var cleared = Context(pathBase: "/identity");
        var cookie = Cookie();

        cookie.Write(written, "value", DateTime.UtcNow.AddDays(1));
        cookie.Clear(cleared);

        static string Attributes(string header, string name) => string.Join(';', header.Split(';', StringSplitOptions.TrimEntries)
            .Where(item => !item.StartsWith("expires=", StringComparison.OrdinalIgnoreCase) && !item.StartsWith(name, StringComparison.Ordinal))
            .Order());

        Assert.Equal(
            Attributes(Header(written), RefreshCookieOptions.SecureName),
            Attributes(Header(cleared), RefreshCookieOptions.SecureName));
        Assert.StartsWith($"{RefreshCookieOptions.SecureName}=;", Header(cleared), StringComparison.Ordinal);
        Assert.Contains("expires=Thu, 01 Jan 1970", Header(cleared), StringComparison.OrdinalIgnoreCase);
        Assert.Equal("no-store", cleared.Response.Headers.CacheControl.ToString());
    }

    [Fact]
    public void SameAsRequest_OverHttp_DropsTheSecurePrefixAndFlag()
    {
        var options = new RefreshCookieOptions { Secure = RefreshCookieSecurePolicy.SameAsRequest };
        var context = Context(scheme: "http");
        context.Request.Headers.Cookie = $"{RefreshCookieOptions.InsecureName}=stored";

        Cookie(options).Write(context, "value", DateTime.UtcNow.AddDays(1));

        Assert.StartsWith($"{RefreshCookieOptions.InsecureName}=value;", Header(context), StringComparison.Ordinal);
        Assert.DoesNotContain("secure", Header(context), StringComparison.OrdinalIgnoreCase);
        Assert.Equal("stored", Cookie(options).Read(context));
    }

    [Fact]
    public void Read_IgnoresEmptyValuesAndOtherNames()
    {
        var context = Context();
        context.Request.Headers.Cookie = $"{RefreshCookieOptions.InsecureName}=other; {RefreshCookieOptions.SecureName}=";

        Assert.Null(Cookie().Read(context));
    }

    [Fact]
    public void ConfiguredNameAndPath_OverrideTheComputedOnes()
    {
        var context = Context(pathBase: "/identity");
        var cookie = Cookie(new RefreshCookieOptions { Name = "__Secure-Custom", Path = "/auth" });

        cookie.Write(context, "value", DateTime.UtcNow.AddDays(1));

        Assert.Equal("__Secure-Custom", cookie.NameFor(context));
        Assert.Contains("path=/auth", Header(context), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void PublicResponses_NeverSerializeTheRefreshToken()
    {
        var user = TestData.User();
        var tokens = new AuthTokens("access", "refresh-secret", DateTime.UtcNow, DateTime.UtcNow.AddDays(7), user);
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        var auth = JsonSerializer.Serialize(AuthResponse.From(tokens), web);
        var login = JsonSerializer.Serialize(LoginResponse.From(LoginResult.Authenticated(tokens)), web);
        var challenge = JsonSerializer.Serialize(LoginResponse.From(LoginResult.TwoFactorRequired("challenge")), web);

        foreach (var json in new[] { auth, login, challenge })
        {
            Assert.DoesNotContain("refreshToken", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("refresh-secret", json, StringComparison.Ordinal);
        }

        Assert.Contains("\"accessToken\":\"access\"", login, StringComparison.Ordinal);
    }
}
