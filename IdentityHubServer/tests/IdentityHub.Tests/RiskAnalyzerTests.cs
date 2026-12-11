using IdentityHub.Application.Common;
using IdentityHub.Application.Common.Access;
using IdentityHub.Domain.Constants;
using static IdentityHub.Tests.AccessTestData;

namespace IdentityHub.Tests;

public class RiskAnalyzerTests
{
    [Fact]
    public void LastAdminRemoved_WhenTheOnlyActiveAdminLosesTheRole()
    {
        var risks = Analyze(
            Snapshot(User("admin", Roles.Admin), User("actor", Manager)),
            [new ScenarioChange(ScenarioChangeTypes.RemoveRole, "admin", Roles.Admin)]);

        var risk = Assert.Single(risks, item => item.Code == RiskCodes.LastAdminRemoved);
        Assert.Equal(RiskSeverity.Critical, risk.Severity);
        Assert.Equal(["admin"], risk.Subjects);
    }

    [Fact]
    public void LastAdminRemoved_WhenTheOnlyActiveAdminIsDeactivated()
    {
        var risks = Analyze(
            Snapshot(User("admin", Roles.Admin), Inactive("old", Roles.Admin), User("actor", Manager)),
            [new ScenarioChange(ScenarioChangeTypes.DeactivateUser, "admin")]);

        Assert.Contains(risks, item => item.Code == RiskCodes.LastAdminRemoved);
    }

    [Fact]
    public void LastAdminRemoved_DoesNotFireWhenAnotherActiveAdminExists()
    {
        var risks = Analyze(
            Snapshot(User("admin", Roles.Admin), User("other", Roles.Admin), User("actor", Manager)),
            [new ScenarioChange(ScenarioChangeTypes.RemoveRole, "admin", Roles.Admin)]);

        Assert.DoesNotContain(risks, item => item.Code == RiskCodes.LastAdminRemoved);
    }

    [Fact]
    public void AuthorWouldLoseRolesManage_WhenTheActorLosesIt()
    {
        var risks = Analyze(
            Snapshot(User("actor", Manager)),
            [new ScenarioChange(ScenarioChangeTypes.RevokePermission, RoleName: Manager, Permission: Permissions.RolesManage)]);

        var risk = Assert.Single(risks, item => item.Code == RiskCodes.AuthorWouldLoseRolesManage);
        Assert.Equal(RiskSeverity.Critical, risk.Severity);
        Assert.Equal(["actor"], risk.Subjects);
    }

    [Fact]
    public void AuthorWouldLoseRolesManage_DoesNotFireForOtherUsers()
    {
        var risks = Analyze(
            Snapshot(User("actor", Roles.Admin), User("u1", Manager)),
            [new ScenarioChange(ScenarioChangeTypes.RevokePermission, RoleName: Manager, Permission: Permissions.RolesManage)]);

        Assert.DoesNotContain(risks, item => item.Code == RiskCodes.AuthorWouldLoseRolesManage);
    }

    [Fact]
    public void UserLeftWithoutRoles_WhenTheLastRoleIsRemoved()
    {
        var risks = Analyze(
            Snapshot(User("actor", Roles.Admin), User("u1", Roles.User), User("u2", Roles.User, Support)),
            [
                new ScenarioChange(ScenarioChangeTypes.RemoveRole, "u1", Roles.User),
                new ScenarioChange(ScenarioChangeTypes.RemoveRole, "u2", Roles.User)
            ]);

        var risk = Assert.Single(risks, item => item.Code == RiskCodes.UserLeftWithoutRoles);
        Assert.Equal(RiskSeverity.Warning, risk.Severity);
        Assert.Equal(["u1"], risk.Subjects);
    }

    [Fact]
    public void SensitivePermissionGained_WhenAUserGainsAManagementPermission()
    {
        var risks = Analyze(
            Snapshot(User("actor", Roles.Admin), User("u1", Support), User("u2", Auditor)),
            [new ScenarioChange(ScenarioChangeTypes.GrantPermission, RoleName: Support, Permission: Permissions.UsersManage)]);

        var risk = Assert.Single(risks, item => item.Code == RiskCodes.SensitivePermissionGained);
        Assert.Equal(["u1"], risk.Subjects);
    }

    [Fact]
    public void SensitivePermissionGained_DoesNotFireForReadPermissions()
    {
        var risks = Analyze(
            Snapshot(User("actor", Roles.Admin), User("u1", Support)),
            [new ScenarioChange(ScenarioChangeTypes.GrantPermission, RoleName: Support, Permission: Permissions.DashboardRead)]);

        Assert.DoesNotContain(risks, item => item.Code == RiskCodes.SensitivePermissionGained);
    }

    [Theory]
    [InlineData(10, false)]
    [InlineData(11, true)]
    public void BulkAccessLoss_FiresAboveTenUsers(int users, bool expected)
    {
        var all = Enumerable.Range(1, users).Select(index => User($"u{index}", Support)).Append(User("actor", Roles.Admin));

        var risks = Analyze(
            Snapshot(all.ToArray()),
            [new ScenarioChange(ScenarioChangeTypes.RevokePermission, RoleName: Support, Permission: Permissions.UsersRead)]);

        Assert.Equal(expected, risks.Any(item => item.Code == RiskCodes.BulkAccessLoss));
    }

    [Fact]
    public void Subjects_AreLimitedToTwenty()
    {
        var all = Enumerable.Range(1, 30).Select(index => User($"u{index}", Support)).Append(User("actor", Roles.Admin));

        var risks = Analyze(
            Snapshot(all.ToArray()),
            [new ScenarioChange(ScenarioChangeTypes.RevokePermission, RoleName: Support, Permission: Permissions.UsersRead)]);

        Assert.Equal(RiskAnalyzer.MaxSubjects, risks.Single(item => item.Code == RiskCodes.BulkAccessLoss).Subjects.Count);
    }

    [Fact]
    public void RejectedChanges_AreListedAndIgnoredInTheCalculation()
    {
        var risks = Analyze(
            Snapshot(User("actor", Manager), User("u1", Support)),
            [
                new ScenarioChange(ScenarioChangeTypes.GrantPermission, RoleName: Support, Permission: Permissions.UsersManage + "x"),
                new ScenarioChange(ScenarioChangeTypes.AssignRole, "u1", Roles.Admin),
                new ScenarioChange(ScenarioChangeTypes.RevokePermission, RoleName: Roles.Admin, Permission: Permissions.RolesManage)
            ],
            actorIsAdmin: false);

        var risk = Assert.Single(risks);
        Assert.Equal(RiskCodes.ChangeRejected, risk.Code);
        Assert.Equal(RiskSeverity.Info, risk.Severity);
        Assert.Equal([ErrorCodes.UnknownPermission, ErrorCodes.AdminRoleRestricted, ErrorCodes.AdminRoleLocked], risk.Subjects);
    }

    [Fact]
    public void Risks_AreOrderedBySeverity()
    {
        var risks = Analyze(
            Snapshot(User("actor", Manager, Roles.Admin), User("u1", Support)),
            [
                new ScenarioChange(ScenarioChangeTypes.DeleteRole, RoleName: "Missing"),
                new ScenarioChange(ScenarioChangeTypes.GrantPermission, RoleName: Support, Permission: Permissions.RolesManage),
                new ScenarioChange(ScenarioChangeTypes.RemoveRole, "actor", Roles.Admin)
            ]);

        Assert.Equal(
            [RiskCodes.LastAdminRemoved, RiskCodes.SensitivePermissionGained, RiskCodes.ChangeRejected],
            risks.Select(item => item.Code));
    }

    private static IReadOnlyList<AccessRisk> Analyze(
        AccessSnapshot before, IReadOnlyList<ScenarioChange> changes, bool actorIsAdmin = true)
    {
        var result = ScenarioApplier.Apply(before, changes, actorIsAdmin);
        return RiskAnalyzer.Analyze(before, result.Snapshot, result.Outcomes, "actor");
    }
}
