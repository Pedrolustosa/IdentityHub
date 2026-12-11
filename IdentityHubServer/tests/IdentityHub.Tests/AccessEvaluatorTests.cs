using IdentityHub.Application.Common.Access;
using IdentityHub.Domain.Constants;
using static IdentityHub.Tests.AccessTestData;

namespace IdentityHub.Tests;

public class AccessEvaluatorTests
{
    [Fact]
    public void Effective_AdminHasEveryCatalogPermissionImplicitly()
    {
        var snapshot = Snapshot(User("a", Roles.Admin));

        var effective = AccessEvaluator.Effective(snapshot, snapshot.FindUser("a")!);

        Assert.Equal(Permissions.All, effective.Select(item => item.Permission));
        Assert.All(effective, item =>
        {
            Assert.True(item.Implicit);
            Assert.Equal([Roles.Admin], item.Sources);
        });
    }

    [Fact]
    public void Effective_CustomRoleHasOnlyGrantedPermissions()
    {
        var snapshot = Snapshot(User("u", Support));

        var effective = AccessEvaluator.Effective(snapshot, snapshot.FindUser("u")!);

        Assert.Equal([Permissions.UsersRead, Permissions.AuditRead], effective.Select(item => item.Permission));
        Assert.All(effective, item => Assert.False(item.Implicit));
    }

    [Fact]
    public void Effective_PermissionsFromSeveralRolesAreSummedWithEverySource()
    {
        var snapshot = Snapshot(User("u", Support, Auditor));

        var effective = AccessEvaluator.Effective(snapshot, snapshot.FindUser("u")!);

        Assert.Equal(
            [Permissions.UsersRead, Permissions.AuditRead, Permissions.DashboardRead],
            effective.Select(item => item.Permission));
        Assert.Equal([Auditor, Support], effective.Single(item => item.Permission == Permissions.AuditRead).Sources);
        Assert.Equal([Support], effective.Single(item => item.Permission == Permissions.UsersRead).Sources);
    }

    [Fact]
    public void DeactivatedUser_HasNoEffectiveAccessAndIsDeniedAsDeactivated()
    {
        var snapshot = Snapshot(Inactive("u", Roles.Admin));
        var user = snapshot.FindUser("u")!;

        var check = AccessEvaluator.Check(snapshot, user, Permissions.UsersRead);

        Assert.Empty(AccessEvaluator.Effective(snapshot, user));
        Assert.False(check.Allowed);
        Assert.Equal(AccessDecisions.DeniedAccountDeactivated, check.Decision);
        Assert.Equal([new AccessTraceStep(Roles.Admin, true)], check.Trace);
    }

    [Fact]
    public void Check_DeniedListsTraceAndTheRolesThatWouldGrant()
    {
        var snapshot = Snapshot(User("u", Roles.User, Support));

        var check = AccessEvaluator.Check(snapshot, snapshot.FindUser("u")!, Permissions.DashboardRead);

        Assert.False(check.Allowed);
        Assert.Equal(AccessDecisions.DeniedNoRole, check.Decision);
        Assert.Equal([new AccessTraceStep(Support, false), new AccessTraceStep(Roles.User, false)], check.Trace);
        Assert.Equal([Auditor, Roles.Admin], check.GrantableBy);
    }

    [Fact]
    public void Check_GrantedWhenAnyRoleGrants()
    {
        var snapshot = Snapshot(User("u", Auditor, Support));

        var check = AccessEvaluator.Check(snapshot, snapshot.FindUser("u")!, Permissions.UsersRead);

        Assert.True(check.Allowed);
        Assert.Equal(AccessDecisions.Granted, check.Decision);
        Assert.Equal([new AccessTraceStep(Auditor, false), new AccessTraceStep(Support, true)], check.Trace);
        Assert.Empty(check.GrantableBy);
    }
}
