using System.Text.Json.Nodes;
using IdentityHub.Api.OpenApi;
using IdentityHub.Api.Security;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.RateLimiting;

namespace IdentityHub.Tests;

public class OpenApiContractTests(OpenApiDocumentFixture fixture) : IClassFixture<OpenApiDocumentFixture>
{
    public const string UpdateVariable = "UPDATE_OPENAPI_SNAPSHOT";

    private static readonly HashSet<string> AnonymousOperations =
    [
        "GET /api/auth/registration-roles",
        "GET /api/auth/registration-options",
        "POST /api/auth/register",
        "POST /api/auth/confirm-email",
        "POST /api/auth/resend-confirmation",
        "POST /api/auth/login",
        "POST /api/auth/login/two-factor",
        "POST /api/auth/forgot-password",
        "POST /api/auth/reset-password",
        "DELETE /api/oidc/session"
    ];

    private static readonly HashSet<string> CookieOperations =
    [
        "POST /api/auth/refresh-token",
        "POST /api/auth/logout"
    ];

    [Fact]
    public void Document_DescribesEveryApiEndpoint()
    {
        Assert.NotEmpty(fixture.ApiDescriptions);
        Assert.Equal(fixture.ApiDescriptions.Count, fixture.Operations().Count());
    }

    [Fact]
    public void EveryOperation_HasASummaryAndAUniqueOperationId()
    {
        var operations = fixture.Operations().ToList();

        Assert.All(operations, item =>
            Assert.False(string.IsNullOrWhiteSpace(item.Operation["summary"]?.GetValue<string>()), Name(item)));
        Assert.All(operations, item =>
            Assert.Matches("^[A-Za-z]+_[A-Za-z]+$", item.Operation["operationId"]?.GetValue<string>() ?? string.Empty));
        Assert.Equal(operations.Count, operations.Select(item => item.Operation["operationId"]!.GetValue<string>()).Distinct().Count());
    }

    [Fact]
    public void EveryOperation_HasATaggedSuccessResponseWithASchemaWhenItReturnsABody()
    {
        foreach (var item in fixture.Operations())
        {
            var responses = item.Operation["responses"]!.AsObject();
            var successes = responses.Where(pair => pair.Key.StartsWith('2')).ToList();

            Assert.True(successes.Count > 0, $"{Name(item)} has no success response.");
            Assert.Single(item.Operation["tags"]!.AsArray());

            foreach (var (status, response) in successes.Where(pair => pair.Key != "204"))
            {
                var content = response!["content"]?.AsObject();
                Assert.True(content is { Count: > 0 }, $"{Name(item)} {status} has no content.");
                Assert.All(content, media => Assert.NotNull(media.Value!["schema"]));
            }
        }
    }

    [Fact]
    public void Security_IsDeclaredOnlyOnOperationsThatRequireAuthorization()
    {
        Assert.Null(fixture.Document["security"]);

        var anonymous = fixture.Operations()
            .Where(item => item.Operation["security"] is not JsonArray { Count: > 0 })
            .Select(Name)
            .ToHashSet();

        Assert.Equal(AnonymousOperations.Order(), anonymous.Order());
    }

    [Fact]
    public void Security_FollowsTheAuthenticationSchemesOfEachEndpoint()
    {
        foreach (var item in fixture.Operations())
        {
            var expected = EndpointAuthorization.Schemes(Describe(item)).Order().ToList();
            var declared = (item.Operation["security"] as JsonArray ?? [])
                .SelectMany(requirement => requirement!.AsObject().Select(pair => pair.Key))
                .Order()
                .ToList();

            Assert.True(expected.SequenceEqual(declared), $"{Name(item)}: expected [{string.Join(", ", expected)}], declared [{string.Join(", ", declared)}].");
        }
    }

    [Fact]
    public void Operations_DeclareTheLimitAndAuthorizationResponses()
    {
        foreach (var item in fixture.Operations())
        {
            var api = Describe(item);
            var responses = item.Operation["responses"]!.AsObject();

            if (api.ActionDescriptor.EndpointMetadata.OfType<EnableRateLimitingAttribute>().Any())
            {
                Assert.True(responses.ContainsKey("429"), $"{Name(item)} is rate limited but does not declare 429.");
                Assert.NotNull(responses["429"]!["headers"]?["Retry-After"]);
            }

            if (EndpointAuthorization.RequiresAuthorization(api))
            {
                Assert.True(responses.ContainsKey("401"), $"{Name(item)} requires authorization but does not declare 401.");
                Assert.True(responses.ContainsKey("403"), $"{Name(item)} requires authorization but does not declare 403.");
            }
        }
    }

    [Fact]
    public void ErrorResponses_UseProblemDetailsWithCodeAndCorrelationId()
    {
        var problem = fixture.Document["components"]!["schemas"]!["ProblemDetails"]!["properties"]!.AsObject();
        Assert.True(problem.ContainsKey("code"));
        Assert.True(problem.ContainsKey("correlationId"));

        foreach (var item in fixture.Operations())
        {
            foreach (var (status, response) in item.Operation["responses"]!.AsObject().Where(pair => pair.Key[0] is '4' or '5'))
            {
                var content = response!["content"]!.AsObject();
                Assert.True(content.Count == 1, $"{Name(item)} {status} should only use problem details.");
                Assert.Equal("#/components/schemas/ProblemDetails",
                    content[StandardResponsesOperationFilter.ProblemContentType]!["schema"]!["$ref"]!.GetValue<string>());
            }
        }
    }

    [Fact]
    public void CookieOperations_DeclareTheCookieSchemeTheCsrfHeaderAndTheirErrors()
    {
        var cookie = fixture.Operations()
            .Where(item => (item.Operation["security"] as JsonArray ?? [])
                .Any(requirement => requirement!.AsObject().ContainsKey(RefreshCookieOptions.SchemeName)))
            .ToList();

        Assert.Equal(CookieOperations.Order(), cookie.Select(Name).Order());

        var scheme = fixture.Document["components"]!["securitySchemes"]![RefreshCookieOptions.SchemeName]!;
        Assert.Equal("apiKey", scheme["type"]!.GetValue<string>());
        Assert.Equal("cookie", scheme["in"]!.GetValue<string>());
        Assert.Equal(RefreshCookieOptions.SecureName, scheme["name"]!.GetValue<string>());

        foreach (var item in cookie)
        {
            var api = Describe(item);
            Assert.NotEmpty(api.ActionDescriptor.EndpointMetadata.OfType<Microsoft.AspNetCore.Authorization.IAllowAnonymous>());

            var header = Assert.Single(item.Operation["parameters"]!.AsArray(), parameter =>
                parameter!["name"]!.GetValue<string>() == CookieCsrfGuard.HeaderName);
            Assert.Equal("header", header!["in"]!.GetValue<string>());
            Assert.True(header["required"]!.GetValue<bool>());
            Assert.Contains("csrf_rejected", item.Operation["responses"]!["403"]!["description"]!.GetValue<string>());
            Assert.Null(item.Operation["requestBody"]);
        }

        var refresh = cookie.Single(item => Name(item) == "POST /api/auth/refresh-token");
        Assert.Contains(
            "refresh_token_missing", refresh.Operation["responses"]!["401"]!["description"]!.GetValue<string>());
    }

    [Fact]
    public void SignInAndCookieResponses_DeclareSetCookieAndNoRefreshTokenInTheBody()
    {
        var setters = fixture.Operations()
            .SelectMany(item => item.Operation["responses"]!.AsObject()
                .Where(pair => pair.Value!["headers"]?["Set-Cookie"] is not null)
                .Select(pair => $"{Name(item)} {pair.Key}"))
            .Order()
            .ToList();

        Assert.Equal(
            new[]
            {
                "POST /api/auth/change-password 204",
                "POST /api/auth/login 200",
                "POST /api/auth/login/two-factor 200",
                "POST /api/auth/logout 204",
                "POST /api/auth/refresh-token 200",
                "POST /api/auth/refresh-token 401",
                "POST /api/auth/reset-password 200"
            }.Order(),
            setters);

        Assert.DoesNotContain("refreshToken", fixture.Json, StringComparison.Ordinal);
        Assert.Null(fixture.Document["components"]!["schemas"]!["RefreshTokenRequest"]);
        Assert.Null(fixture.Document["components"]!["schemas"]!["LogoutRequest"]);
    }

    [Fact]
    public void Snapshot_MatchesTheGeneratedDocument()
    {
        var path = OpenApiDocumentFixture.SnapshotPath;

        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, fixture.Json);
            return;
        }

        Assert.True(File.Exists(path), $"Missing {path}. {HowToUpdate}");
        var saved = File.ReadAllText(path).ReplaceLineEndings("\n");
        Assert.True(saved == fixture.Json, $"The OpenAPI document changed. {HowToUpdate}");
    }

    private const string HowToUpdate =
        "If the change is intended, run: UPDATE_OPENAPI_SNAPSHOT=1 dotnet test --filter FullyQualifiedName~OpenApiContractTests.Snapshot_MatchesTheGeneratedDocument (in IdentityHubServer) and commit docs/openapi/identityhub.v1.json.";

    private ApiDescription Describe((string Path, string Method, JsonObject Operation) item)
    {
        var id = item.Operation["operationId"]!.GetValue<string>();
        return fixture.ApiDescriptions.Single(api => OpenApiTags.OperationId(
            api.ActionDescriptor.RouteValues["controller"], api.ActionDescriptor.RouteValues["action"]) == id);
    }

    private static string Name((string Path, string Method, JsonObject Operation) item) => $"{item.Method} {item.Path}";
}
