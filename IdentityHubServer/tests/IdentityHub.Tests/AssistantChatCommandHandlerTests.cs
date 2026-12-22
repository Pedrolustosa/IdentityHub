using System.Text.Json;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Assistant;
using IdentityHub.Application.Features.Assistant.Commands;
using IdentityHub.Application.Features.Assistant.Handler;
using IdentityHub.Application.Features.Assistant.Tools;
using IdentityHub.Application.Requests;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;
using Microsoft.Extensions.Logging;
using Moq;

namespace IdentityHub.Tests;

public class AssistantChatCommandHandlerTests
{
    private const string Question = "How many admins are there? my password is Secret123";

    private readonly FakeAiClient ai = new();
    private readonly Mock<IAccountService> accountService = new();
    private readonly Mock<IAuditLogRepository> auditLogs = new();
    private readonly Mock<IAuditService> audit = new();
    private readonly Mock<IPermissionService> permissions = new();
    private readonly CapturingLoggerProvider logs = new();
    private PermissionsResponse callerPermissions = new(true, Permissions.All, []);

    public AssistantChatCommandHandlerTests()
    {
        permissions.Setup(service => service.GetUserPermissionsAsync(
                "admin-1", It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => callerPermissions);
    }

    private AssistantChatCommandHandler CreateHandler()
    {
        var registry = new ToolRegistry(
        [
            new CountUsersTool(accountService.Object),
            new SearchUsersTool(accountService.Object),
            new GetUserTool(accountService.Object),
            new ListAuditEventsTool(auditLogs.Object),
            new CountAuditEventsTool(auditLogs.Object)
        ], Logger<ToolRegistry>());

        return new AssistantChatCommandHandler(
            ai, registry, permissions.Object, audit.Object, Logger<AssistantChatCommandHandler>());
    }

    private ILogger<T> Logger<T>()
    {
        return new LoggerFactory([logs]).CreateLogger<T>();
    }

    private static AssistantChatCommand Command(string language = "en")
    {
        return new AssistantChatCommand(
            [new AssistantMessageRequest("user", Question)], language, "admin-1", ["Support"], "agent", "127.0.0.1");
    }

    private void SetupAdminCount(int count)
    {
        accountService.Setup(service => service.ListUsersAsync(null, "Admin", null, 1, 1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PagedResponse<UserListItemDto>([], 1, 1, count, count));
    }

    [Fact]
    public async Task Chat_WithToolCall_RunsToolAndReturnsFinalText()
    {
        SetupAdminCount(2);
        ai.ReturnsToolCall("toolu_1", "count_users", """{"role":"Admin"}""")
            .ReturnsText("There are 2 admins.");

        var result = await CreateHandler().HandleAsync(Command(), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("There are 2 admins.", result.Value!.Reply);
        Assert.Equal(["count_users"], result.Value.ToolsUsed);
        Assert.Equal(2, ai.Calls.Count);

        var followUp = ai.Calls[1];
        Assert.Equal(3, followUp.Count);
        Assert.Equal("assistant", followUp[1].Role);
        Assert.Equal("user", followUp[2].Role);

        var toolResult = followUp[2].Content[0];
        Assert.Equal("tool_result", toolResult.GetProperty("type").GetString());
        Assert.Equal("toolu_1", toolResult.GetProperty("tool_use_id").GetString());
        Assert.False(toolResult.GetProperty("is_error").GetBoolean());
        Assert.Equal("""{"count":2}""", toolResult.GetProperty("content").GetString());
    }

    [Fact]
    public async Task Chat_WhenToolRoundsExceeded_ReturnsPartialAnswerWithWarning()
    {
        SetupAdminCount(1);
        ai.MaxToolRounds = 2;
        ai.ReturnsToolCall("toolu_x", "count_users", """{"role":"Admin"}""", "Checking the users.");

        var result = await CreateHandler().HandleAsync(Command(), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(3, ai.Calls.Count);
        Assert.Contains("Checking the users.", result.Value!.Reply);
        Assert.EndsWith(AssistantPrompt.RoundLimitWarning("en"), result.Value.Reply);
        Assert.Equal(["count_users"], result.Value.ToolsUsed);
    }

    [Fact]
    public async Task Chat_WithInvalidToolArguments_ReturnsToolErrorToModel()
    {
        ai.ReturnsToolCall("toolu_1", "search_users", """{"limit":500,"role":"Owner"}""")
            .ReturnsText("I could not search with those filters.");

        var result = await CreateHandler().HandleAsync(Command(), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var toolResult = ai.Calls[1][2].Content[0];
        Assert.True(toolResult.GetProperty("is_error").GetBoolean());
        accountService.Verify(service => service.ListUsersAsync(
            It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<bool?>(), It.IsAny<int>(), It.IsAny<int>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Chat_WhenDisabled_ReturnsAiDisabled()
    {
        ai.IsEnabled = false;

        var result = await CreateHandler().HandleAsync(Command(), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorKind.Unavailable, result.Kind);
        Assert.Equal(ErrorCodes.AiDisabled, result.Code);
        Assert.Empty(ai.Calls);
    }

    [Fact]
    public async Task Chat_WhenClientFails_ReturnsAiUnavailable()
    {
        ai.Returns(() => Result<AiResponse>.Failure(ErrorKind.BadGateway, "provider body", ErrorCodes.AiUnavailable));

        var result = await CreateHandler().HandleAsync(Command(), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorKind.BadGateway, result.Kind);
        Assert.Equal(ErrorCodes.AiUnavailable, result.Code);
        Assert.DoesNotContain("provider body", result.Error);
    }

    [Fact]
    public async Task Chat_WhenClientThrows_ReturnsAiUnavailable()
    {
        ai.Returns(() => throw new HttpRequestException("boom"));

        var result = await CreateHandler().HandleAsync(Command(), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorCodes.AiUnavailable, result.Code);
    }

    [Fact]
    public async Task Chat_WhenClientThrows_LogsStableWarningWithoutTheConversation()
    {
        ai.Returns(() => throw new HttpRequestException($"provider echoed: {Question}"));

        var result = await CreateHandler().HandleAsync(Command(), CancellationToken.None);

        Assert.Equal(ErrorCodes.AiUnavailable, result.Code);
        var log = Assert.Single(logs.Logs);
        Assert.Equal(LogLevel.Warning, log.Level);
        Assert.Equal("ASSISTANT_CHAT_FAILED operation=assistant.chat exception=HttpRequestException", log.Message);
        Assert.DoesNotContain("Secret123", log.Message);
        Assert.Null(log.Exception);
    }

    [Fact]
    public async Task Chat_WhenCancelled_PropagatesWithoutLogging()
    {
        using var cancellation = new CancellationTokenSource();
        ai.Returns(() =>
        {
            cancellation.Cancel();
            throw new OperationCanceledException(cancellation.Token);
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => CreateHandler().HandleAsync(Command(), cancellation.Token));
        Assert.Empty(logs.Logs);
    }

    [Fact]
    public async Task Chat_RecordsAuditWithToolNamesOnly()
    {
        SetupAdminCount(2);
        ai.ReturnsToolCall("toolu_1", "count_users", """{"role":"Admin"}""")
            .ReturnsText("There are 2 admins.");

        AuditEntry? recorded = null;
        audit.Setup(service => service.RecordAsync(It.IsAny<AuditEntry>(), It.IsAny<CancellationToken>()))
            .Callback<AuditEntry, CancellationToken>((entry, _) => recorded = entry)
            .Returns(Task.CompletedTask);

        await CreateHandler().HandleAsync(Command(), CancellationToken.None);

        Assert.NotNull(recorded);
        Assert.Equal(AuditAction.AssistantQuery, recorded.Action);
        Assert.Equal("admin-1", recorded.ActorUserId);
        Assert.Equal("count_users", recorded.Details);
        Assert.DoesNotContain("Secret123", recorded.ToString());
        Assert.DoesNotContain("admins", recorded.ToString());
    }

    [Fact]
    public async Task Chat_WhenAuditThrows_StillReturnsReply()
    {
        ai.ReturnsText("Hello.");
        audit.Setup(service => service.RecordAsync(It.IsAny<AuditEntry>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException());

        var result = await CreateHandler().HandleAsync(Command(), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("Hello.", result.Value!.Reply);
        Assert.Empty(result.Value.ToolsUsed);
    }

    [Fact]
    public async Task Chat_OffersOnlyTheToolsTheCallerMayUse()
    {
        callerPermissions = new PermissionsResponse(false, [Permissions.UsersRead], []);
        ai.ReturnsText("Hello.");

        await CreateHandler().HandleAsync(Command(), CancellationToken.None);

        Assert.Equal(["count_users", "search_users", "get_user"], ai.OfferedTools.Single());
        permissions.Verify(
            service => service.GetUserPermissionsAsync(
                "admin-1", It.Is<IEnumerable<string>>(roles => roles.SequenceEqual(new[] { "Support" })),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Chat_ForbiddenToolCall_IsDeniedAuditedAndNeverRun()
    {
        callerPermissions = new PermissionsResponse(false, [Permissions.UsersRead], []);
        var recorded = new List<AuditEntry>();
        audit.Setup(service => service.RecordAsync(It.IsAny<AuditEntry>(), It.IsAny<CancellationToken>()))
            .Callback((AuditEntry entry, CancellationToken _) => recorded.Add(entry));
        ai.ReturnsToolCall("toolu_1", "list_audit_events", "{}").ReturnsText("I cannot see the audit log.");

        var result = await CreateHandler().HandleAsync(Command(), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!.ToolsUsed);
        var toolResult = ai.Calls[1][2].Content[0];
        Assert.True(toolResult.GetProperty("is_error").GetBoolean());
        Assert.Equal(
            """{"error":"permission_denied","permission":"audit.read"}""", toolResult.GetProperty("content").GetString());
        auditLogs.VerifyNoOtherCalls();
        var denied = Assert.Single(recorded, entry => entry.Action == AuditAction.AssistantToolDenied);
        Assert.Equal("tool list_audit_events; missing audit.read", denied.Details);
        Assert.False(denied.Succeeded);
        Assert.Equal("admin-1", denied.ActorUserId);
        Assert.Equal("none", Assert.Single(recorded, entry => entry.Action == AuditAction.AssistantQuery).Details);
    }

    [Fact]
    public async Task Chat_EffectivePermissionsIncludingTemporaryGrants_AllowTheTool()
    {
        callerPermissions = new PermissionsResponse(false, [Permissions.AuditRead], []);
        auditLogs.Setup(repository => repository.ListAsync(
                null, null, null, null, null, 1, 1, It.IsAny<CancellationToken>(), null))
            .ReturnsAsync(new PagedResponse<AuditLogDto>([], 1, 1, 4, 4));
        ai.ReturnsToolCall("toolu_1", "count_audit_events", "{}").ReturnsText("Four events.");

        var result = await CreateHandler().HandleAsync(Command(), CancellationToken.None);

        Assert.Equal(["count_audit_events"], result.Value!.ToolsUsed);
        Assert.Equal(["list_audit_events", "count_audit_events"], ai.OfferedTools[0]);
    }
}
