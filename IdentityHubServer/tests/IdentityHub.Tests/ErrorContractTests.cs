using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using IdentityHub.Api.Extensions;
using IdentityHub.Api.Observability;
using IdentityHub.Application.Common;
using IdentityHub.Infrastructure.Settings;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace IdentityHub.Tests;

public partial class ErrorContractTests
{
    private static readonly IReadOnlyList<FieldInfo> Catalog = typeof(ErrorCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(field => field is { IsLiteral: true } && field.FieldType == typeof(string))
        .ToList();

    private static IEnumerable<string> CatalogCodes =>
        Catalog.Select(constant => (string)constant.GetRawConstantValue()!);

    [GeneratedRegex("^[a-z][a-z0-9]*(_[a-z0-9]+)*$")]
    private static partial Regex SnakeCase();

    [GeneratedRegex(@"^\|\s*`([a-z][a-z0-9_]*)`\s*\|", RegexOptions.Multiline)]
    private static partial Regex DocumentedCode();

    [Fact]
    public void Catalog_CodesAreSnakeCaseShortAndUnique()
    {
        Assert.NotEmpty(Catalog);

        foreach (var code in CatalogCodes)
        {
            Assert.Matches(SnakeCase(), code);
            Assert.InRange(code.Length, 1, 64);
        }

        Assert.Equal(CatalogCodes.Count(), CatalogCodes.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Catalog_EveryCodeIsUsedBySourceCode()
    {
        var sources = Directory
            .EnumerateFiles(Path.Combine(RepositoryRoot(), "IdentityHubServer", "src"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                && Path.GetFileName(path) != "ErrorCodes.cs")
            .Select(File.ReadAllText)
            .ToList();

        var unused = Catalog
            .Where(field => !sources.Any(source => source.Contains($"ErrorCodes.{field.Name}", StringComparison.Ordinal)))
            .Select(field => field.Name)
            .ToList();

        Assert.Empty(unused);
    }

    [Fact]
    public void Documentation_ListsExactlyTheCatalog()
    {
        var document = File.ReadAllText(Path.Combine(RepositoryRoot(), "docs", "errors.md"));
        var documented = DocumentedCode().Matches(document).Select(match => match.Groups[1].Value).ToList();

        Assert.Equal(documented.Count, documented.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(CatalogCodes.Order(StringComparer.Ordinal), documented.Order(StringComparer.Ordinal));
    }

    public static TheoryData<ErrorKind, int> Kinds() => new()
    {
        { ErrorKind.Validation, StatusCodes.Status400BadRequest },
        { ErrorKind.Unauthorized, StatusCodes.Status401Unauthorized },
        { ErrorKind.Forbidden, StatusCodes.Status403Forbidden },
        { ErrorKind.NotFound, StatusCodes.Status404NotFound },
        { ErrorKind.Conflict, StatusCodes.Status409Conflict },
        { ErrorKind.Unavailable, StatusCodes.Status503ServiceUnavailable },
        { ErrorKind.BadGateway, StatusCodes.Status502BadGateway },
        { ErrorKind.TooManyRequests, StatusCodes.Status429TooManyRequests }
    };

    [Fact]
    public void Kinds_CoverEveryErrorKind()
    {
        Assert.Equal(
            Enum.GetValues<ErrorKind>().Order(),
            Kinds().Select(row => (ErrorKind)row[0]).Order());
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task Problem_ForEveryKind_CarriesStatusCodeAndCorrelationId(ErrorKind kind, int status)
    {
        var services = new ServiceCollection().AddLogging().AddCorrelatedProblemDetails();
        services.AddControllers();
        await using var provider = services.BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = provider };
        ObjectResult? result = null;
        var middleware = new CorrelationIdMiddleware(
            httpContext =>
            {
                var controller = new ContractController
                {
                    ControllerContext = new ControllerContext { HttpContext = httpContext }
                };
                result = (ObjectResult)controller.ToProblem(Result.Failure(kind, "Failure.", ErrorCodes.InvalidRequest));
                return Task.CompletedTask;
            },
            NullLogger<CorrelationIdMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        var problem = Assert.IsAssignableFrom<ProblemDetails>(result!.Value);
        Assert.Equal(status, result.StatusCode);
        Assert.Equal(status, problem.Status);
        Assert.Equal(ErrorCodes.InvalidRequest, problem.Extensions["code"]);
        Assert.Equal(CorrelationIdMiddleware.Find(context), problem.Extensions["correlationId"]);
        Assert.False(string.IsNullOrEmpty(problem.Extensions["correlationId"] as string));
    }

    [Theory]
    [InlineData(400, "invalid_request")]
    [InlineData(401, "authentication_required")]
    [InlineData(403, "permission_denied")]
    [InlineData(404, "not_found")]
    [InlineData(405, "method_not_allowed")]
    [InlineData(409, "invalid_request")]
    [InlineData(413, "request_too_large")]
    [InlineData(415, "unsupported_media_type")]
    [InlineData(429, "rate_limited")]
    [InlineData(500, "internal_error")]
    [InlineData(503, "internal_error")]
    public void DefaultCode_ForStatusWithoutCode_IsFromTheCatalog(int status, string code)
    {
        Assert.Equal(code, StructuredLoggingExtensions.DefaultCode(status));
        Assert.Contains(code, CatalogCodes);
    }

    [Fact]
    public async Task Conflict_DuplicateOpenRegistration_HasTheGenericCode()
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();
        var request = new
        {
            fullName = "Contract User",
            email = $"{Guid.NewGuid():N}@identityhub.test",
            password = TestSecrets.NewPassword(),
            role = "User"
        };

        Assert.Equal(
            HttpStatusCode.Created,
            (await ApiTestFactory.SendAsync(client, HttpMethod.Post, "/api/auth/register", request)).StatusCode);

        await AssertProblemAsync(
            await ApiTestFactory.SendAsync(client, HttpMethod.Post, "/api/auth/register", request),
            HttpStatusCode.Conflict, ErrorCodes.RegistrationConflict);
    }

    [Fact]
    public async Task RealPaths_CarryStatusCodeAndCorrelationId()
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();
        var admin = await AdminAsync(factory, client);

        await AssertProblemAsync(
            await ApiTestFactory.SendAsync(
                client, HttpMethod.Patch, $"/api/users/{Guid.Empty}/status", new { isActive = false }, admin),
            HttpStatusCode.NotFound, ErrorCodes.UserNotFound);

        await AssertProblemAsync(
            await ApiTestFactory.SendAsync(client, HttpMethod.Post, "/api/auth/reset-password", new
            {
                email = $"{Guid.NewGuid():N}@identityhub.test",
                token = "not-a-token",
                newPassword = TestSecrets.NewPassword()
            }),
            HttpStatusCode.BadRequest, ErrorCodes.InvalidResetToken);

        await AssertProblemAsync(
            await ApiTestFactory.SendAsync(client, HttpMethod.Post, "/api/auth/login", new { }),
            HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);

        await AssertProblemAsync(
            await ApiTestFactory.SendAsync(client, HttpMethod.Post, "/api/auth/register", new
            {
                fullName = "Contract User",
                email = $"{Guid.NewGuid():N}@identityhub.test",
                password = TestSecrets.NewPassword(),
                role = "Admin"
            }),
            HttpStatusCode.Forbidden, ErrorCodes.RoleNotAllowed);

        await AssertProblemAsync(
            await ApiTestFactory.SendAsync(client, HttpMethod.Post, "/api/assistant/chat", new
            {
                messages = new[] { new { role = "user", content = "Hello" } },
                language = "en"
            }, admin),
            HttpStatusCode.ServiceUnavailable, ErrorCodes.AiDisabled);

        await AssertProblemAsync(
            await ApiTestFactory.SendAsync(client, HttpMethod.Get, "/api/does-not-exist", null, admin),
            HttpStatusCode.NotFound, ErrorCodes.NotFound);
    }

    [Fact]
    public async Task Forbidden_MissingPermission_HasPermissionDenied()
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();
        var email = $"{Guid.NewGuid():N}@identityhub.test";
        var password = TestSecrets.NewPassword();
        await ApiTestFactory.SendAsync(client, HttpMethod.Post, "/api/auth/register", new
        {
            fullName = "Contract User",
            email,
            password,
            role = "User"
        });
        var (_, token, _) = await ApiTestFactory.SignInAsync(client, email, password);

        await AssertProblemAsync(
            await ApiTestFactory.SendAsync(client, HttpMethod.Get, "/api/users", null, token),
            HttpStatusCode.Forbidden, ErrorCodes.PermissionDenied);
    }

    [Fact]
    public async Task Unauthorized_EveryCause_HasTheSameBody()
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();
        var (_, access, _) = await ApiTestFactory.SignInAsync(client, TestSecrets.AdminEmail, factory.AdminPassword);

        var responses = new List<HttpResponseMessage>
        {
            await ApiTestFactory.SendAsync(client, HttpMethod.Get, "/api/users/me"),
            await ApiTestFactory.SendAsync(client, HttpMethod.Get, "/api/users/me", null, "not-a-token"),
            await ApiTestFactory.SendAsync(client, HttpMethod.Get, "/api/users/me", null, Expired(factory, access)),
            await ApiTestFactory.SendAsync(
                client, HttpMethod.Get, "/api/users/me", null, null, ("X-Api-Key", "ihk_" + new string('0', 32)))
        };

        var bodies = new List<string>();

        foreach (var response in responses)
        {
            await AssertProblemAsync(response, HttpStatusCode.Unauthorized, ErrorCodes.AuthenticationRequired);
            bodies.Add(Stable(await response.Content.ReadAsStringAsync()));
        }

        Assert.Single(bodies.Distinct(StringComparer.Ordinal));
        Assert.All(responses.Take(3), response => Assert.StartsWith(
            "Bearer", Assert.Single(response.Headers.WwwAuthenticate).Scheme, StringComparison.Ordinal));
        Assert.Equal("ApiKey", Assert.Single(responses[3].Headers.WwwAuthenticate).ToString());
    }

    [Fact]
    public async Task Unauthorized_ApiKey_AlwaysAnswersWithItsOwnSchemeAndTheSameBody()
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();
        var admin = await AdminAsync(factory, client);
        using var created = await ApiTestFactory.SendAsync(
            client, HttpMethod.Post, "/api/api-keys", new { name = "Contract key", scope = "ReadOnly" }, admin);
        var key = await ApiTestFactory.ReadAsync(created);
        var secret = key.GetProperty("key").GetString()!;
        using var accepted = await ApiTestFactory.SendAsync(
            client, HttpMethod.Get, "/api/users/me", null, null, ("X-Api-Key", secret));
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Empty(accepted.Headers.WwwAuthenticate);
        using var revoked = await ApiTestFactory.SendAsync(
            client, HttpMethod.Delete, $"/api/api-keys/{key.GetProperty("apiKey").GetProperty("id").GetString()}", null, admin);
        Assert.True(revoked.IsSuccessStatusCode);

        var bodies = new List<string>();

        foreach (var (value, bearer) in new[]
                 {
                     (secret, null), ("ihk_" + new string('0', 32), null), (new string('x', 300), null), (secret, admin)
                 })
        {
            using var response = await ApiTestFactory.SendAsync(
                client, HttpMethod.Get, "/api/users/me", null, bearer, ("X-Api-Key", value));
            Assert.Equal("ApiKey", Assert.Single(response.Headers.WwwAuthenticate).ToString());
            await AssertProblemAsync(response, HttpStatusCode.Unauthorized, ErrorCodes.AuthenticationRequired);
            bodies.Add(Stable(await response.Content.ReadAsStringAsync()));
        }

        using var missing = await ApiTestFactory.SendAsync(client, HttpMethod.Get, "/api/users/me");
        Assert.Equal("Bearer", Assert.Single(missing.Headers.WwwAuthenticate).ToString());
        bodies.Add(Stable(await missing.Content.ReadAsStringAsync()));
        Assert.Single(bodies.Distinct(StringComparer.Ordinal));

        using var jwtOnly = await ApiTestFactory.SendAsync(
            client, HttpMethod.Get, "/api/two-factor/status", null, null, ("X-Api-Key", secret));
        Assert.Equal(HttpStatusCode.Unauthorized, jwtOnly.StatusCode);
        Assert.Equal("Bearer", Assert.Single(jwtOnly.Headers.WwwAuthenticate).ToString());
    }

    private static async Task<string> AdminAsync(ApiTestFactory factory, HttpClient client)
    {
        var (_, token, _) = await ApiTestFactory.SignInAsync(client, TestSecrets.AdminEmail, factory.AdminPassword);
        var next = TestSecrets.NewPassword();
        using var changed = await ApiTestFactory.SendAsync(
            client, HttpMethod.Post, "/api/auth/change-password",
            new { currentPassword = factory.AdminPassword, newPassword = next, confirmNewPassword = next }, token);
        Assert.True(changed.IsSuccessStatusCode);

        return (await ApiTestFactory.SignInAsync(client, TestSecrets.AdminEmail, next)).Access;
    }

    private static string Expired(ApiTestFactory factory, string access)
    {
        var jwt = factory.Services.GetRequiredService<IOptions<JwtSettings>>().Value;
        var claims = new JwtSecurityTokenHandler().ReadJwtToken(access).Claims
            .Where(claim => claim.Type is not ("exp" or "nbf" or "iat" or "iss" or "aud"));

        return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
            jwt.Issuer, jwt.Audience, claims,
            notBefore: DateTime.UtcNow.AddHours(-2), expires: DateTime.UtcNow.AddHours(-1),
            signingCredentials: new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)) { KeyId = jwt.KeyId },
                SecurityAlgorithms.HmacSha256)));
    }

    private static string Stable(string body)
    {
        var node = JsonNode.Parse(body)!.AsObject();
        node.Remove("correlationId");
        node.Remove("traceId");
        return node.ToJsonString();
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await ApiTestFactory.ReadAsync(response);
        Assert.Equal((int)status, body.GetProperty("status").GetInt32());
        Assert.Equal(code, body.GetProperty("code").GetString());
        Assert.False(string.IsNullOrEmpty(body.GetProperty("correlationId").GetString()));
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null
            && !(Directory.Exists(Path.Combine(directory.FullName, "IdentityHubServer"))
                && Directory.Exists(Path.Combine(directory.FullName, "docs"))))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }

    private sealed class ContractController : ControllerBase;
}
