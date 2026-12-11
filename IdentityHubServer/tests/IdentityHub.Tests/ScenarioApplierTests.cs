using IdentityHub.Application.Common;
using IdentityHub.Application.Common.Access;
using IdentityHub.Domain.Constants;
using static IdentityHub.Tests.AccessTestData;

namespace IdentityHub.Tests;

public class ScenarioApplierTests
{
    [Fact]
    public void Apply_ReturnsNewSnapshotAndNeverChangesTheOriginal()
    {
        var original = Snapshot(User("u1", Support), User("u2", Auditor));
        var rolesBefore = Describe(original.Roles.Values.Select(role => $"{role.Name}:{string.Join(',', role.Permissions.Order())}"));
        var usersBefore = Describe(original.Users.Values.Select(user => $"{user.Id}:{user.IsActive}:{string.Join(',', user.Roles.Order())}"));

        var result = ScenarioApplier.Apply(original,
        [
            new ScenarioChange(ScenarioChangeTypes.AssignRole, "u1", Auditor),
            new ScenarioChange(ScenarioChangeTypes.RemoveRole, "u2", Auditor),
            new ScenarioChange(ScenarioChangeTypes.RevokePermission, RoleName: Support, Permission: Permissions.UsersRead),
            new ScenarioChange(ScenarioChangeTypes.GrantPermission, RoleName: Empty, Permission: Permissions.AuditRead),
            new ScenarioChange(ScenarioChangeTypes.DeactivateUser, "u1")
        ], actorIsAdmin: true);

        Assert.All(result.Outcomes, outcome => Assert.Equal(ScenarioChangeStatus.Applied, outcome.Status));
        Assert.NotSame(original, result.Snapshot);
        Assert.Equal(rolesBefore, Describe(original.Roles.Values.Select(role => $"{role.Name}:{string.Join(',', role.Permissions.Order())}")));
        Assert.Equal(usersBefore, Describe(original.Users.Values.Select(user => $"{user.Id}:{user.IsActive}:{string.Join(',', user.Roles.Order())}")));
        Assert.False(result.Snapshot.FindUser("u1")!.IsActive);
        Assert.Contains(Auditor, result.Snapshot.FindUser("u1")!.Roles);
        Assert.DoesNotContain(Permissions.UsersRead, result.Snapshot.FindRole(Support)!.Permissions);
    }

    [Fact]
    public void RevokePermission_AffectsEveryUserOfTheRole()
    {
        var before = Snapshot(User("u1", Support), User("u2", Support), User("u3", Auditor));

        var result = ScenarioApplier.Apply(before,
            [new ScenarioChange(ScenarioChangeTypes.RevokePermission, RoleName: Support, Permission: Permissions.UsersRead)],
            actorIsAdmin: true);
        var impacts = AccessEvaluator.Diff(before, result.Snapshot);

        Assert.Equal(["u1", "u2"], impacts.Select(impact => impact.UserId).Order());
        Assert.All(impacts, impact => Assert.Equal([Permissions.UsersRead], impact.Lost));
    }

    [Fact]
    public void GrantPermission_ToRoleWithoutUsersAffectsNobody()
    {
        var before = Snapshot(User("u1", Support));

        var result = ScenarioApplier.Apply(before,
            [new ScenarioChange(ScenarioChangeTypes.GrantPermission, RoleName: Empty, Permission: Permissions.UsersManage)],
            actorIsAdmin: true);

        Assert.Equal(ScenarioChangeStatus.Applied, result.Outcomes.Single().Status);
        Assert.Empty(AccessEvaluator.Diff(before, result.Snapshot));
    }

    [Theory]
    [InlineData(ScenarioChangeTypes.GrantPermission, Roles.Admin, Permissions.UsersRead, ErrorCodes.AdminRoleLocked)]
    [InlineData(ScenarioChangeTypes.RevokePermission, Roles.Admin, Permissions.UsersRead, ErrorCodes.AdminRoleLocked)]
    [InlineData(ScenarioChangeTypes.GrantPermission, Support, "unknown.permission", ErrorCodes.UnknownPermission)]
    [InlineData(ScenarioChangeTypes.GrantPermission, "Missing", Permissions.UsersRead, ErrorCodes.RoleNotFound)]
    [InlineData(ScenarioChangeTypes.DeleteRole, "Missing", null, ErrorCodes.RoleNotFound)]
    [InlineData(ScenarioChangeTypes.DeleteRole, Roles.User, null, ErrorCodes.SystemRoleProtected)]
    public void InvalidRoleChanges_AreRejectedWithTheRealErrorCodes(string type, string role, string? permission, string code)
    {
        var before = Snapshot(User("u1", Support));

        var result = ScenarioApplier.Apply(before, [new ScenarioChange(type, RoleName: role, Permission: permission)], true);

        var outcome = Assert.Single(result.Outcomes);
        Assert.Equal(ScenarioChangeStatus.Rejected, outcome.Status);
        Assert.Equal(code, outcome.Code);
    }

    [Fact]
    public void UserChanges_RejectUnknownUsersAndRolesAndAdminForNonAdmins()
    {
        var before = Snapshot(User("u1", Support));

        var result = ScenarioApplier.Apply(before,
        [
            new ScenarioChange(ScenarioChangeTypes.AssignRole, "missing", Auditor),
            new ScenarioChange(ScenarioChangeTypes.AssignRole, "u1", "Missing"),
            new ScenarioChange(ScenarioChangeTypes.AssignRole, "u1", Roles.Admin),
            new ScenarioChange(ScenarioChangeTypes.DeactivateUser, "missing")
        ], actorIsAdmin: false);

        Assert.Equal(
            [ErrorCodes.UserNotFound, ErrorCodes.RoleNotFound, ErrorCodes.AdminRoleRestricted, ErrorCodes.UserNotFound],
            result.Outcomes.Select(outcome => outcome.Code));
        Assert.Equal([Support], result.Snapshot.FindUser("u1")!.Roles);
    }

    [Fact]
    public void DeleteRole_InUseIsRejected()
    {
        var before = Snapshot(User("u1", Support), User("u2", Support));

        var result = ScenarioApplier.Apply(before, [new ScenarioChange(ScenarioChangeTypes.DeleteRole, RoleName: Support)], true);

        Assert.Equal(ErrorCodes.RoleInUse, result.Outcomes.Single().Code);
        Assert.NotNull(result.Snapshot.FindRole(Support));
    }

    [Fact]
    public void DeleteRole_PassesWhenEarlierChangesRemoveItFromEveryUser()
    {
        var before = Snapshot(User("u1", Support), User("u2", Support, Auditor));

        var result = ScenarioApplier.Apply(before,
        [
            new ScenarioChange(ScenarioChangeTypes.RemoveRole, "u1", Support),
            new ScenarioChange(ScenarioChangeTypes.RemoveRole, "u2", Support),
            new ScenarioChange(ScenarioChangeTypes.DeleteRole, RoleName: Support)
        ], actorIsAdmin: true);

        Assert.All(result.Outcomes, outcome => Assert.Equal(ScenarioChangeStatus.Applied, outcome.Status));
        Assert.Null(result.Snapshot.FindRole(Support));
    }

    [Fact]
    public void DeleteRole_OrderMatters()
    {
        var before = Snapshot(User("u1", Support));

        var result = ScenarioApplier.Apply(before,
        [
            new ScenarioChange(ScenarioChangeTypes.DeleteRole, RoleName: Support),
            new ScenarioChange(ScenarioChangeTypes.RemoveRole, "u1", Support)
        ], actorIsAdmin: true);

        Assert.Equal([ErrorCodes.RoleInUse, null], result.Outcomes.Select(outcome => outcome.Code));
        Assert.NotNull(result.Snapshot.FindRole(Support));
    }

    [Fact]
    public void RejectedChanges_AreNotAppliedAndTheRestContinue()
    {
        var before = Snapshot(User("u1", Support));

        var result = ScenarioApplier.Apply(before,
        [
            new ScenarioChange(ScenarioChangeTypes.GrantPermission, RoleName: Support, Permission: "unknown.permission"),
            new ScenarioChange(ScenarioChangeTypes.GrantPermission, RoleName: Support, Permission: Permissions.DashboardRead)
        ], actorIsAdmin: true);

        Assert.Equal([ScenarioChangeStatus.Rejected, ScenarioChangeStatus.Applied], result.Outcomes.Select(outcome => outcome.Status));
        Assert.Equal(
            [Permissions.AuditRead, Permissions.DashboardRead, Permissions.UsersRead],
            result.Snapshot.FindRole(Support)!.Permissions.Order());
    }

    private static string Describe(IEnumerable<string> items)
    {
        return string.Join('|', items.Order(StringComparer.Ordinal));
    }
}
