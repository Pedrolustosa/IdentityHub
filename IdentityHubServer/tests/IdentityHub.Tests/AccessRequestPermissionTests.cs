using IdentityHub.Application.Common.Access;
using IdentityHub.Application.Features.Role.Handler;
using IdentityHub.Application.Features.Role.Query;
using IdentityHub.Domain.Constants;
using IdentityHub.Infrastructure.Identity;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using static IdentityHub.Tests.AccessRequestTestContext;

namespace IdentityHub.Tests;

public sealed class AccessRequestPermissionTests : IDisposable
{
    private readonly AccessRequestTestContext test = new();

    public void Dispose() => test.Dispose();

    [Fact]
    public async Task BeforeApproval_TemporaryPermissionsAreNotGranted()
    {
        await test.RequestAsync(AuditorRole, requester: WeakReviewer);

        var permissions = await test.PermissionsOfAsync(WeakReviewer);

        Assert.Equal([Permissions.AccessReview], permissions.Permissions);
        Assert.Empty(permissions.TemporaryGrants);
    }

    [Fact]
    public async Task DuringGrant_TemporaryPermissionsAddToPermanentOnes()
    {
        var grant = await test.GrantAsync(AuditorRole, 4, WeakReviewer);

        var permissions = await test.PermissionsOfAsync(WeakReviewer);

        Assert.Equal([Permissions.AuditRead, Permissions.AccessReview], permissions.Permissions);
        var temporary = Assert.Single(permissions.TemporaryGrants);
        Assert.Equal("Auditor", temporary.RoleName);
        Assert.Equal(grant.GrantExpiresAt, temporary.ExpiresAt);
        Assert.Equal(DateTimeKind.Utc, temporary.ExpiresAt.Kind);
        Assert.True(await test.PermissionService.HasUserPermissionAsync(WeakReviewer, RolesOf(WeakReviewer), Permissions.AuditRead));
    }

    [Fact]
    public async Task RightAfterGrantExpiresAt_PermissionsAreGone_WithoutTheSweep()
    {
        await test.GrantAsync(AuditorRole, 1, WeakReviewer);
        Assert.Contains(Permissions.AuditRead, (await test.PermissionsOfAsync(WeakReviewer)).Permissions);

        test.Clock.Advance(TimeSpan.FromHours(1));

        var permissions = await test.PermissionsOfAsync(WeakReviewer);

        Assert.DoesNotContain(Permissions.AuditRead, permissions.Permissions);
        Assert.Empty(permissions.TemporaryGrants);
        Assert.False(await test.PermissionService.HasUserPermissionAsync(WeakReviewer, RolesOf(WeakReviewer), Permissions.AuditRead));
    }

    [Fact]
    public async Task Revoke_RemovesPermissionsImmediately()
    {
        var grant = await test.GrantAsync(AuditorRole, 4, WeakReviewer);
        Assert.Contains(Permissions.AuditRead, (await test.PermissionsOfAsync(WeakReviewer)).Permissions);

        var result = await test.RevokeHandler().HandleAsync(RevokeCommand(grant.Id), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.DoesNotContain(Permissions.AuditRead, (await test.PermissionsOfAsync(WeakReviewer)).Permissions);
    }

    [Fact]
    public async Task Approve_InvalidatesTheCachedPermissions()
    {
        var request = await test.RequestAsync(AuditorRole, requester: WeakReviewer);
        Assert.DoesNotContain(Permissions.AuditRead, (await test.PermissionsOfAsync(WeakReviewer)).Permissions);

        await test.ApproveHandler().HandleAsync(ApproveCommand(request.Id, 4), CancellationToken.None);

        Assert.Contains(Permissions.AuditRead, (await test.PermissionsOfAsync(WeakReviewer)).Permissions);
    }

    [Fact]
    public async Task Cache_NeverServesAGrantAfterItExpires()
    {
        await test.GrantAsync(AuditorRole, 1, WeakReviewer);
        test.Clock.Advance(TimeSpan.FromMinutes(59) + TimeSpan.FromSeconds(30));

        Assert.Contains(Permissions.AuditRead, (await test.PermissionsOfAsync(WeakReviewer)).Permissions);

        test.Clock.Advance(TimeSpan.FromSeconds(31));

        Assert.DoesNotContain(Permissions.AuditRead, (await test.PermissionsOfAsync(WeakReviewer)).Permissions);
    }

    [Fact]
    public async Task Cache_ExpiresAfterSixtySecondsWithoutGrants()
    {
        Assert.Equal([Permissions.AccessReview], (await test.PermissionsOfAsync(WeakReviewer)).Permissions);

        test.AddRaw(Granted(WeakReviewer, AuditorRole, "Auditor", test.Clock.UtcNow, 4));

        Assert.Equal([Permissions.AccessReview], (await test.PermissionsOfAsync(WeakReviewer)).Permissions);

        test.Clock.Advance(TimeSpan.FromSeconds(60));

        Assert.Contains(Permissions.AuditRead, (await test.PermissionsOfAsync(WeakReviewer)).Permissions);
    }

    [Fact]
    public async Task GetMyPermissions_IncludesTemporaryGrants()
    {
        await test.GrantAsync(AuditorRole, 4, WeakReviewer);

        var result = await new GetMyPermissionsQueryHandler(test.PermissionService)
            .HandleAsync(new GetMyPermissionsQuery(WeakReviewer, RolesOf(WeakReviewer)), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.False(result.Value!.IsAdmin);
        Assert.Contains(Permissions.AuditRead, result.Value.Permissions);
        Assert.Equal("Auditor", Assert.Single(result.Value.TemporaryGrants).RoleName);
    }

    [Fact]
    public async Task UserDtoRoles_DoNotIncludeTheTemporaryRole()
    {
        await test.GrantAsync(AuditorRole, 4, WeakReviewer);

        var user = await test.Identity.FindByIdAsync(WeakReviewer);

        Assert.Equal(["Approver", Roles.User], user!.Roles.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task AccessSimulator_SeesActiveTemporaryGrantsAsAnExtraSource()
    {
        var grant = await test.GrantAsync(AuditorRole, 4, WeakReviewer);
        var reader = new AccessSnapshotReader(
            test.Context,
            test.Services.GetRequiredService<RoleManager<ApplicationRole>>(),
            test.Services.GetRequiredService<UserManager<ApplicationUser>>(),
            test.Clock);

        var user = await reader.FindUserAsync(WeakReviewer, CancellationToken.None);
        var snapshot = new AccessSnapshot(await reader.LoadRolesAsync(CancellationToken.None), [user!]);
        var effective = AccessEvaluator.Effective(snapshot, snapshot.FindUser(WeakReviewer)!);

        var audit = Assert.Single(effective, item => item.Permission == Permissions.AuditRead);
        Assert.Empty(audit.Sources);
        var source = Assert.Single(audit.TemporarySources);
        Assert.Equal("Auditor", source.Role);
        Assert.Equal(grant.GrantExpiresAt, source.ExpiresAt);
        Assert.True(AccessEvaluator.Check(snapshot, snapshot.FindUser(WeakReviewer)!, Permissions.AuditRead).Allowed);

        test.Clock.Advance(TimeSpan.FromHours(4));

        var later = await reader.FindUserAsync(WeakReviewer, CancellationToken.None);
        Assert.Empty(later!.Grants);
    }
}
