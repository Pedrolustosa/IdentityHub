using System.Text.Json;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Assistant;
using IdentityHub.Application.Features.Assistant.Tools;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;
using Microsoft.Extensions.Logging;
using Moq;

namespace IdentityHub.Tests;

public class AssistantToolsTests
{
    private static readonly string[] SensitiveFields = ["password", "hash", "token", "securitystamp", "\"id\""];

    private readonly Mock<IAccountService> accountService = new();
    private readonly Mock<IAuditLogRepository> auditLogs = new();
    private readonly CapturingLoggerProvider logs = new();

    private static readonly AssistantCaller Admin = new("admin-1", true, new HashSet<string>());

    private ToolRegistry CreateRegistry()
    {
        return new ToolRegistry(
        [
            new CountUsersTool(accountService.Object),
            new SearchUsersTool(accountService.Object),
            new GetUserTool(accountService.Object),
            new ListAuditEventsTool(auditLogs.Object),
            new CountAuditEventsTool(auditLogs.Object)
        ], new LoggerFactory([logs]).CreateLogger<ToolRegistry>());
    }

    private static JsonElement Json(string json)
    {
        return JsonDocument.Parse(json).RootElement.Clone();
    }

    [Theory]
    [InlineData("search_users", """{"limit":21}""")]
    [InlineData("search_users", """{"role":"Owner"}""")]
    [InlineData("search_users", """{"isActive":"yes"}""")]
    [InlineData("count_users", """{"password":"x"}""")]
    [InlineData("get_user", """{}""")]
    [InlineData("list_audit_events", """{"limit":26}""")]
    [InlineData("list_audit_events", """{"action":"DropDatabase"}""")]
    [InlineData("count_audit_events", """{"from":"yesterday"}""")]
    [InlineData("count_audit_events", """{"from":"2026-12-10T00:00:00Z","to":"2026-12-01T00:00:00Z"}""")]
    [InlineData("delete_user", """{}""")]
    public async Task InvalidArguments_ReturnToolError(string tool, string input)
    {
        var result = await CreateRegistry().ExecuteAsync(Admin, tool, Json(input), CancellationToken.None);

        Assert.True(result.IsError);
        Assert.Contains("error", result.Content);
    }

    [Fact]
    public async Task SearchUsers_ReturnsOnlySafeFields()
    {
        accountService.Setup(service => service.ListUsersAsync("ali", null, true, 1, 5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PagedResponse<UserListItemDto>(
                [new UserListItemDto("user-1", "Alice", "alice@identityhub.dev", "+5581", ["Admin"], true)], 1, 5, 1, 1));

        var result = await CreateRegistry().ExecuteAsync(
            Admin, "search_users", Json("""{"query":"ali","isActive":true,"limit":5}"""), CancellationToken.None);

        Assert.False(result.IsError);
        Assert.Contains("alice@identityhub.dev", result.Content);
        Assert.DoesNotContain("user-1", result.Content);
        Assert.DoesNotContain("+5581", result.Content);
        AssertNoSensitiveFields(result.Content);
    }

    [Fact]
    public async Task GetUser_ReturnsOnlySafeFields()
    {
        accountService.Setup(service => service.FindByEmailAsync("alice@identityhub.dev"))
            .ReturnsAsync(new UserDto("user-1", "Alice", "alice@identityhub.dev", null, ["User"]));
        accountService.Setup(service => service.IsActiveAsync("user-1")).ReturnsAsync(false);

        var result = await CreateRegistry().ExecuteAsync(
            Admin, "get_user", Json("""{"email":"alice@identityhub.dev"}"""), CancellationToken.None);

        Assert.False(result.IsError);
        Assert.Contains("\"isActive\":false", result.Content);
        Assert.DoesNotContain("user-1", result.Content);
        AssertNoSensitiveFields(result.Content);
    }

    [Fact]
    public async Task GetUser_WhenNotFound_ReturnsFoundFalse()
    {
        var result = await CreateRegistry().ExecuteAsync(
            Admin, "get_user", Json("""{"email":"nobody@identityhub.dev"}"""), CancellationToken.None);

        Assert.False(result.IsError);
        Assert.Equal("""{"found":false}""", result.Content);
    }

    [Fact]
    public async Task ListAuditEvents_PassesFiltersAndOmitsUserAgent()
    {
        var from = new DateTime(2026, 12, 9, 0, 0, 0, DateTimeKind.Utc);
        auditLogs.Setup(repository => repository.ListAsync(
                null, AuditAction.LoginFailed, false, from, null, 1, 25, It.IsAny<CancellationToken>(), "carol@identityhub.dev"))
            .ReturnsAsync(new PagedResponse<AuditLogDto>(
            [
                new AuditLogDto(Guid.NewGuid(), from, AuditAction.LoginFailed, "carol@identityhub.dev", null,
                    "10.0.0.1", "Mozilla/5.0 SecretAgent", "invalid_credentials", false)
            ], 1, 25, 1, 1));

        var result = await CreateRegistry().ExecuteAsync(
            Admin, "list_audit_events",
            Json("""{"action":"loginfailed","succeeded":false,"from":"2026-12-09T00:00:00Z","actorEmail":"carol@identityhub.dev","limit":25}"""),
            CancellationToken.None);

        Assert.False(result.IsError);
        Assert.Contains("invalid_credentials", result.Content);
        Assert.Contains("\"action\":\"LoginFailed\"", result.Content);
        Assert.DoesNotContain("SecretAgent", result.Content);
    }

    [Fact]
    public async Task CountAuditEvents_ReturnsTotalCount()
    {
        auditLogs.Setup(repository => repository.ListAsync(
                null, AuditAction.LoginSuccess, null, null, null, 1, 1, It.IsAny<CancellationToken>(), null))
            .ReturnsAsync(new PagedResponse<AuditLogDto>([], 1, 1, 7, 7));

        var result = await CreateRegistry().ExecuteAsync(
            Admin, "count_audit_events", Json("""{"action":"LoginSuccess"}"""), CancellationToken.None);

        Assert.False(result.IsError);
        Assert.Equal("""{"count":7}""", result.Content);
    }

    private static void AssertNoSensitiveFields(string content)
    {
        var lower = content.ToLowerInvariant();

        foreach (var field in SensitiveFields)
        {
            Assert.DoesNotContain(field, lower);
        }
    }

    [Fact]
    public void EveryTool_DeclaresAKnownPermission()
    {
        var registry = CreateRegistry();
        var none = new AssistantCaller("user-1", false, new HashSet<string>());

        Assert.Empty(registry.DefinitionsFor(none));
        Assert.Equal(5, registry.DefinitionsFor(Admin).Count);
        Assert.All(
            new IAssistantTool[]
            {
                new CountUsersTool(accountService.Object), new SearchUsersTool(accountService.Object), new GetUserTool(accountService.Object),
                new ListAuditEventsTool(auditLogs.Object), new CountAuditEventsTool(auditLogs.Object)
            },
            tool => Assert.Contains(tool.Permission, Permissions.All));
    }

    [Theory]
    [InlineData("count_users", "users.read")]
    [InlineData("search_users", "users.read")]
    [InlineData("get_user", "users.read")]
    [InlineData("list_audit_events", "audit.read")]
    [InlineData("count_audit_events", "audit.read")]
    public async Task Execute_WithoutThePermission_ReturnsPermissionDeniedWithoutCallingTheService(
        string tool, string permission)
    {
        var other = permission == Permissions.UsersRead ? Permissions.AuditRead : Permissions.UsersRead;
        var caller = new AssistantCaller("user-1", false, new HashSet<string> { other });

        var result = await CreateRegistry().ExecuteAsync(caller, tool, Json("{}"), CancellationToken.None);

        Assert.True(result.IsError);
        Assert.Equal(permission, result.DeniedPermission);
        Assert.Contains("permission_denied", result.Content);
        accountService.VerifyNoOtherCalls();
        auditLogs.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Execute_WhenTheToolThrows_LogsOnlyTheToolNameAndReturnsTheSameError()
    {
        accountService.Setup(service => service.ListUsersAsync(
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<bool?>(), It.IsAny<int>(), It.IsAny<int>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("query for carla@corp.test failed"));

        var result = await CreateRegistry().ExecuteAsync(
            Admin, "search_users", Json("""{"query":"carla"}"""), CancellationToken.None);

        Assert.True(result.IsError);
        Assert.Null(result.DeniedPermission);
        Assert.Contains("The tool failed to run.", result.Content);
        var log = Assert.Single(logs.Logs);
        Assert.Equal(LogLevel.Warning, log.Level);
        Assert.Equal("ASSISTANT_TOOL_FAILED tool=search_users exception=InvalidOperationException", log.Message);
        Assert.DoesNotContain("carla", log.Message);
        Assert.Null(log.Exception);
    }

    [Fact]
    public async Task Execute_WithoutThePermission_DoesNotLogAToolFailure()
    {
        var caller = new AssistantCaller("user-1", false, new HashSet<string>());

        var result = await CreateRegistry().ExecuteAsync(caller, "count_users", Json("{}"), CancellationToken.None);

        Assert.Equal(Permissions.UsersRead, result.DeniedPermission);
        Assert.Contains("permission_denied", result.Content);
        Assert.Empty(logs.Logs);
    }

    [Fact]
    public async Task SearchUsers_QueryLongerThanTheUsersEndpointAllows_IsRejected()
    {
        var input = Json($$"""{"query":"{{new string('a', 101)}}"}""");

        var result = await CreateRegistry().ExecuteAsync(Admin, "search_users", input, CancellationToken.None);

        Assert.True(result.IsError);
        accountService.VerifyNoOtherCalls();
    }
}
