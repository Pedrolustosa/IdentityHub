using System.Reflection;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Common.Access;
using IdentityHub.Application.Features.Access;
using IdentityHub.Application.Features.Access.Handler;
using IdentityHub.Application.Features.Access.Query;
using IdentityHub.Application.Requests;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Constants;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static IdentityHub.Tests.AccessTestData;

namespace IdentityHub.Tests;

public class AccessHandlerTests
{
    private const string Actor = "actor";

    private readonly Mock<IAccessSnapshotReader> reader = new();
    private readonly Dictionary<string, AccessUser> users = new(StringComparer.Ordinal);

    public AccessHandlerTests()
    {
        reader.Setup(item => item.LoadRolesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(DefaultRoles());

        reader.Setup(item => item.LoadUsersAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IEnumerable<string> ids, CancellationToken _) =>
                ids.Where(users.ContainsKey).Select(id => users[id]).ToList());

        reader.Setup(item => item.FindUserAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) => users.GetValueOrDefault(id));

        reader.Setup(item => item.GetUserIdsByRoleAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string role, int limit, CancellationToken _) =>
                users.Values.Where(user => user.Roles.Contains(role)).Select(user => user.Id).Take(limit).ToList());

        Add(User(Actor, Roles.Admin) with { FullName = "Alice Actor", Email = "alice@corp.test" });
    }

    [Fact]
    public void SimulateRequest_RejectsMoreThanTwentyChanges()
    {
        var change = new ScenarioChangeRequest(ScenarioChangeTypes.DeleteRole, RoleName: Support);

        Assert.True(RequestValidation.IsValid(new SimulateRequest(Enumerable.Repeat(change, 20).ToList())));
        Assert.False(RequestValidation.IsValid(new SimulateRequest(Enumerable.Repeat(change, 21).ToList())));
        Assert.False(RequestValidation.IsValid(new SimulateRequest([])));
    }

    [Theory]
    [InlineData("Unknown", null, null, null)]
    [InlineData(ScenarioChangeTypes.AssignRole, null, Support, null)]
    [InlineData(ScenarioChangeTypes.GrantPermission, null, Support, null)]
    [InlineData(ScenarioChangeTypes.DeleteRole, null, null, null)]
    public void ScenarioChangeRequest_RequiresTheFieldsOfItsType(string type, string? userId, string? role, string? permission)
    {
        Assert.False(RequestValidation.IsValid(new ScenarioChangeRequest(type, userId, role, permission)));
    }

    [Fact]
    public void ExplainRequest_RequiresExactlyOneOfCheckOrSimulate()
    {
        var check = new CheckAccessRequest("u1", Permissions.UsersRead);
        var simulate = new SimulateRequest([new ScenarioChangeRequest(ScenarioChangeTypes.DeleteRole, RoleName: Support)]);

        Assert.True(RequestValidation.IsValid(new ExplainRequest("pt", check)));
        Assert.True(RequestValidation.IsValid(new ExplainRequest("en", Simulate: simulate)));
        Assert.False(RequestValidation.IsValid(new ExplainRequest("en")));
        Assert.False(RequestValidation.IsValid(new ExplainRequest("en", check, simulate)));
        Assert.False(RequestValidation.IsValid(new ExplainRequest("es", check)));
    }

    [Fact]
    public async Task Simulate_HandlerRejectsMoreThanTwentyChanges()
    {
        var changes = Enumerable.Repeat(new ScenarioChange(ScenarioChangeTypes.DeleteRole, RoleName: Support), 21).ToList();

        var result = await Simulate(changes);

        Assert.Equal(ErrorKind.Validation, result.Kind);
    }

    [Fact]
    public async Task Simulate_MoreThanFiveHundredAffectedUsersIsTooBroad()
    {
        AddMany(501, Support);

        var result = await Simulate(
            [new ScenarioChange(ScenarioChangeTypes.RevokePermission, RoleName: Support, Permission: Permissions.UsersRead)]);

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorKind.Validation, result.Kind);
        Assert.Equal(ErrorCodes.SimulationTooBroad, result.Code);
        reader.Verify(item => item.LoadUsersAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Simulate_ListsAtMostTwoHundredAffectedUsersWithTruncatedCount()
    {
        AddMany(250, Support);

        var result = await Simulate(
            [new ScenarioChange(ScenarioChangeTypes.RevokePermission, RoleName: Support, Permission: Permissions.UsersRead)]);

        Assert.True(result.IsSuccess);
        Assert.Equal(200, result.Value!.AffectedUsers.Count);
        Assert.Equal(50, result.Value.TruncatedCount);
        Assert.Equal(250, result.Value.Summary.AffectedUsers);
        Assert.Equal(250, result.Value.Summary.UsersLosingAccess);
        Assert.Equal(0, result.Value.Summary.UsersGainingAccess);
        Assert.Equal(
            result.Value.AffectedUsers.Select(user => user.FullName).Order(StringComparer.OrdinalIgnoreCase),
            result.Value.AffectedUsers.Select(user => user.FullName));
    }

    [Fact]
    public async Task Simulate_ReportsChangesSummaryAndRisksWithNames()
    {
        Add(User("u1", Support) with { FullName = "Bob" });

        var result = await Simulate(
        [
            new ScenarioChange(ScenarioChangeTypes.GrantPermission, RoleName: Support, Permission: Permissions.UsersManage),
            new ScenarioChange(ScenarioChangeTypes.DeleteRole, RoleName: Roles.User)
        ]);

        var response = result.Value!;
        Assert.Equal([ScenarioChangeStatus.Applied, ScenarioChangeStatus.Rejected], response.Changes.Select(change => change.Status));
        Assert.Equal(ErrorCodes.SystemRoleProtected, response.Changes[1].Code);
        Assert.Equal(1, response.Summary.RejectedChanges);
        var affected = Assert.Single(response.AffectedUsers);
        Assert.Equal([Permissions.UsersManage], affected.Gained);
        Assert.Equal(["Bob"], response.Risks.Single(risk => risk.Code == RiskCodes.SensitivePermissionGained).Subjects);
        Assert.Equal([ErrorCodes.SystemRoleProtected], response.Risks.Single(risk => risk.Code == RiskCodes.ChangeRejected).Subjects);
    }

    [Fact]
    public async Task Simulate_LoadsAdminsWhenAnAdminRoleIsRemoved()
    {
        Add(User("other", Roles.Admin));

        var result = await Simulate([new ScenarioChange(ScenarioChangeTypes.RemoveRole, "other", Roles.Admin)]);

        Assert.DoesNotContain(result.Value!.Risks, risk => risk.Code == RiskCodes.LastAdminRemoved);
        reader.Verify(item => item.GetUserIdsByRoleAsync(Roles.Admin, It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Holders_UsesEvaluatorAndKeepsPagingAndOrder()
    {
        IReadOnlyCollection<string>? requested = null;
        Add(User("a", Roles.Admin) with { FullName = "Ana" });
        Add(User("b", Support) with { FullName = "Bruno" });
        Add(User("c", Roles.User) with { FullName = "Carla" });
        Add(Inactive("d", Support) with { FullName = "Diego" });

        reader.Setup(item => item.ListPermissionCandidateIdsAsync(
                It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .Callback((IReadOnlyCollection<string> roles, CancellationToken _) => requested = roles)
            .ReturnsAsync((IReadOnlyCollection<string> _, CancellationToken _) => users.Keys.ToList());

        var handler = new ListPermissionHoldersQueryHandler(reader.Object);
        var result = await handler.HandleAsync(new ListPermissionHoldersQuery(Permissions.UsersRead, 2, 2), CancellationToken.None);

        Assert.Equal([Roles.Admin, Support], requested!.Order(StringComparer.Ordinal));
        var response = result.Value!;
        Assert.Equal((2, 2, 3, 2), (response.Page, response.PageSize, response.TotalCount, response.TotalPages));
        Assert.Equal(["Bruno"], response.Items.Select(item => item.FullName));
        Assert.Equal([Support], response.Items[0].ViaRoles);
        Assert.Contains(response.Items[0].Sources, source => source.Type == ListPermissionHoldersQueryHandler.RoleSource);
    }

    [Theory]
    [InlineData("unknown.permission", 1, 20)]
    [InlineData(Permissions.UsersRead, 1, 101)]
    [InlineData(Permissions.UsersRead, 0, 20)]
    [InlineData(Permissions.UsersRead, Paging.MaxPage + 1, 20)]
    public async Task Holders_RejectsUnknownPermissionsAndInvalidPages(string permission, int page, int pageSize)
    {
        var handler = new ListPermissionHoldersQueryHandler(reader.Object);

        var result = await handler.HandleAsync(new ListPermissionHoldersQuery(permission, page, pageSize), CancellationToken.None);

        Assert.Equal(ErrorKind.Validation, result.Kind);
    }

    [Fact]
    public async Task Effective_UnknownUserReturnsNotFound()
    {
        var handler = new GetEffectiveAccessQueryHandler(reader.Object);

        var result = await handler.HandleAsync(new GetEffectiveAccessQuery("missing"), CancellationToken.None);

        Assert.Equal(ErrorKind.NotFound, result.Kind);
        Assert.Equal(ErrorCodes.UserNotFound, result.Code);
    }

    [Fact]
    public async Task Check_UnknownPermissionIsRejected()
    {
        var handler = new CheckAccessQueryHandler(new AccessInspector(reader.Object));

        var result = await handler.HandleAsync(new CheckAccessQuery(Actor, "nope"), CancellationToken.None);

        Assert.Equal(ErrorCodes.UnknownPermission, result.Code);
    }

    [Fact]
    public async Task Explain_SendsOnlyLabelsAndMapsTheReplyBack()
    {
        Add(User("u1", Support) with { FullName = "Carla Secret", Email = "carla@corp.test" });
        var ai = new FakeAiClient().ReturnsText("user_1 loses users.read.");
        var handler = new ExplainAccessQueryHandler(
            ai, new AccessInspector(reader.Object), NullLogger<ExplainAccessQueryHandler>.Instance);

        var result = await handler.HandleAsync(
            new ExplainAccessQuery("en", null, new SimulateAccessQuery(
                [new ScenarioChange(ScenarioChangeTypes.RevokePermission, RoleName: Support, Permission: Permissions.UsersRead)],
                Actor, true)),
            CancellationToken.None);

        var sent = string.Join('\n', ai.Calls.SelectMany(call => call).Select(message => message.Content.ToString()));
        Assert.DoesNotContain("Carla", sent);
        Assert.DoesNotContain("carla@corp.test", sent);
        Assert.DoesNotContain("Alice", sent);
        Assert.DoesNotContain("alice@corp.test", sent);
        Assert.DoesNotContain("\"u1\"", sent);
        Assert.Contains("user_1", sent);
        Assert.Single(ai.Calls);
        Assert.Contains("Carla Secret loses users.read.", result.Value!.Explanation);
    }

    [Fact]
    public async Task Explain_CheckRecomputesTheResultOnTheServer()
    {
        Add(User("u1", Support) with { FullName = "Dora" });
        var ai = new FakeAiClient().ReturnsText("user_1 is allowed.");
        var handler = new ExplainAccessQueryHandler(
            ai, new AccessInspector(reader.Object), NullLogger<ExplainAccessQueryHandler>.Instance);

        var result = await handler.HandleAsync(
            new ExplainAccessQuery("pt", new CheckAccessQuery("u1", Permissions.UsersRead), null), CancellationToken.None);

        var sent = ai.Calls.Single().Single().Content.ToString();
        Assert.Contains("\"allowed\":true", sent);
        Assert.Contains("\"decision\":\"granted\"", sent);
        Assert.DoesNotContain("Dora", sent);
        Assert.Equal("Dora is allowed.", result.Value!.Explanation);
        reader.Verify(item => item.FindUserAsync("u1", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Explain_LimitsTheReplyToEightLines()
    {
        Add(User("u1", Support));
        var ai = new FakeAiClient().ReturnsText(string.Join('\n', Enumerable.Range(1, 12).Select(index => $"line {index}")));
        var handler = new ExplainAccessQueryHandler(
            ai, new AccessInspector(reader.Object), NullLogger<ExplainAccessQueryHandler>.Instance);

        var result = await handler.HandleAsync(
            new ExplainAccessQuery("en", new CheckAccessQuery("u1", Permissions.UsersRead), null), CancellationToken.None);

        Assert.Equal(AccessExplainPrompt.MaxLines, result.Value!.Explanation.Split('\n').Length);
    }

    [Fact]
    public async Task Explain_AiDisabledReturnsAiDisabled()
    {
        var ai = new FakeAiClient { IsEnabled = false };
        var handler = new ExplainAccessQueryHandler(
            ai, new AccessInspector(reader.Object), NullLogger<ExplainAccessQueryHandler>.Instance);

        var result = await handler.HandleAsync(
            new ExplainAccessQuery("en", new CheckAccessQuery(Actor, Permissions.UsersRead), null), CancellationToken.None);

        Assert.Equal(ErrorKind.Unavailable, result.Kind);
        Assert.Equal(ErrorCodes.AiDisabled, result.Code);
        Assert.Empty(ai.Calls);
    }

    [Fact]
    public async Task Explain_ProviderFailureReturnsAiUnavailable()
    {
        var ai = new FakeAiClient().Returns(() => throw new HttpRequestException("down"));
        var handler = new ExplainAccessQueryHandler(
            ai, new AccessInspector(reader.Object), NullLogger<ExplainAccessQueryHandler>.Instance);

        var result = await handler.HandleAsync(
            new ExplainAccessQuery("en", new CheckAccessQuery(Actor, Permissions.UsersRead), null), CancellationToken.None);

        Assert.Equal(ErrorKind.BadGateway, result.Kind);
        Assert.Equal(ErrorCodes.AiUnavailable, result.Code);
    }

    [Fact]
    public async Task Explain_ProviderFailureLogsStableWarningWithoutTheProviderMessage()
    {
        var logs = new CapturingLoggerProvider();
        var ai = new FakeAiClient().Returns(() => throw new HttpRequestException("provider said: alice@corp.test"));
        var handler = new ExplainAccessQueryHandler(
            ai, new AccessInspector(reader.Object), new LoggerFactory([logs]).CreateLogger<ExplainAccessQueryHandler>());

        var result = await handler.HandleAsync(
            new ExplainAccessQuery("en", new CheckAccessQuery(Actor, Permissions.UsersRead), null), CancellationToken.None);

        Assert.Equal(ErrorCodes.AiUnavailable, result.Code);
        var log = Assert.Single(logs.Logs);
        Assert.Equal(LogLevel.Warning, log.Level);
        Assert.Equal("ASSISTANT_CHAT_FAILED operation=access.explain exception=HttpRequestException", log.Message);
        Assert.DoesNotContain("alice", log.Message);
        Assert.Null(log.Exception);
    }

    [Fact]
    public void Reader_ExposesOnlyReadOperations()
    {
        var methods = typeof(IAccessSnapshotReader).GetMethods(BindingFlags.Public | BindingFlags.Instance);

        Assert.NotEmpty(methods);
        Assert.All(methods, method => Assert.Matches("^(Load|Get|Find|List)", method.Name));
    }

    private async Task<Result<SimulationResponse>> Simulate(IReadOnlyList<ScenarioChange> changes)
    {
        var handler = new SimulateAccessQueryHandler(new AccessInspector(reader.Object));
        return await handler.HandleAsync(new SimulateAccessQuery(changes, Actor, true), CancellationToken.None);
    }

    private void Add(AccessUser user)
    {
        users[user.Id] = user;
    }

    private void AddMany(int count, string role)
    {
        foreach (var index in Enumerable.Range(1, count))
        {
            Add(User($"m{index:D4}", role) with { FullName = $"Member {count - index:D4}" });
        }
    }
}
