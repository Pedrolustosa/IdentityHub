using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using static IdentityHub.Tests.AccessRequestTestContext;

namespace IdentityHub.Tests;

public sealed class AccessRequestHandlerTests : IDisposable
{
    private readonly AccessRequestTestContext test = new();

    public void Dispose() => test.Dispose();

    [Fact]
    public async Task Create_ValidRequest_IsPendingAndAuditedWithoutReason()
    {
        var result = await test.CreateHandler().HandleAsync(CreateCommand(SupportRole, 4), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(AccessRequestStatus.Pending, result.Value!.Status);
        Assert.Equal("Support", result.Value.RoleName);
        Assert.Equal("requester@example.test", result.Value.RequesterEmail);
        test.Audit.Verify(
            audit => audit.RecordAsync(
                It.Is<AuditEntry>(entry => entry.Action == AuditAction.AccessRequested
                    && entry.Succeeded
                    && entry.TargetUserId == Requester
                    && entry.Details == "Support (4h)"
                    && !entry.Details!.Contains("incident")),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Create_NotRequestableRole_IsRejected()
    {
        var result = await test.CreateHandler().HandleAsync(CreateCommand(OpsRole), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorCodes.RoleNotRequestable, result.Code);
    }

    [Fact]
    public async Task Create_HoursAboveRoleMaximum_IsRejected()
    {
        var result = await test.CreateHandler().HandleAsync(CreateCommand(SupportRole, 9), CancellationToken.None);

        Assert.Equal(ErrorKind.Validation, result.Kind);
    }

    [Fact]
    public async Task Create_RoleAlreadyHeldPermanently_ReturnsRoleAlreadyAssigned()
    {
        var result = await test.CreateHandler().HandleAsync(
            CreateCommand(SupportRole, requester: Reviewer) with { RoleId = "r-reviewer" }, CancellationToken.None);

        Assert.Equal(ErrorCodes.RoleNotRequestable, result.Code);

        test.Context.Roles.Single(role => role.Id == "r-reviewer").IsRequestable = true;
        test.Context.Roles.Single(role => role.Id == "r-reviewer").MaxGrantHours = 8;
        await test.Context.SaveChangesAsync();

        result = await test.CreateHandler().HandleAsync(
            CreateCommand("r-reviewer", requester: Reviewer), CancellationToken.None);

        Assert.Equal(ErrorKind.Conflict, result.Kind);
        Assert.Equal(ErrorCodes.RoleAlreadyAssigned, result.Code);
    }

    [Fact]
    public async Task Create_Duplicate_ReturnsRequestAlreadyOpen()
    {
        await test.RequestAsync(SupportRole);

        var pending = await test.CreateHandler().HandleAsync(CreateCommand(SupportRole), CancellationToken.None);
        Assert.Equal(ErrorCodes.RequestAlreadyOpen, pending.Code);

        await test.GrantAsync(AuditorRole);

        var active = await test.CreateHandler().HandleAsync(CreateCommand(AuditorRole), CancellationToken.None);
        Assert.Equal(ErrorCodes.RequestAlreadyOpen, active.Code);
    }

    [Fact]
    public async Task Create_FourthPending_ReturnsTooManyPending()
    {
        await test.RequestAsync(SupportRole);
        await test.RequestAsync(AuditorRole);
        await test.RequestAsync(BillingRole);

        var result = await test.CreateHandler().HandleAsync(CreateCommand(AnalystRole, 2), CancellationToken.None);

        Assert.Equal(ErrorKind.Conflict, result.Kind);
        Assert.Equal(ErrorCodes.TooManyPending, result.Code);
    }

    [Theory]
    [InlineData("too short")]
    [InlineData("                  ")]
    [InlineData("   short    ")]
    public async Task Create_ShortOrBlankReason_IsRejected(string reason)
    {
        var result = await test.CreateHandler().HandleAsync(CreateCommand(SupportRole, reason: reason), CancellationToken.None);

        Assert.Equal(ErrorKind.Validation, result.Kind);
    }

    [Fact]
    public async Task Create_AdminRole_IsNotRequestableByDefault()
    {
        test.Context.Roles.Single(role => role.Id == AdminRole).IsRequestable = true;
        test.Context.Roles.Single(role => role.Id == AdminRole).MaxGrantHours = 4;
        await test.Context.SaveChangesAsync();

        var result = await test.CreateHandler().HandleAsync(CreateCommand(AdminRole), CancellationToken.None);

        Assert.Equal(ErrorCodes.RoleNotRequestable, result.Code);
    }

    [Fact]
    public async Task Approve_ByDifferentReviewer_GrantsForChosenHours()
    {
        var request = await test.RequestAsync(SupportRole, 8);

        var result = await test.ApproveHandler().HandleAsync(ApproveCommand(request.Id, 2, note: "ok"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(AccessRequestStatus.Approved, result.Value!.Status);
        Assert.True(result.Value.IsActive);
        Assert.Equal(2, result.Value.GrantedHours);
        Assert.Equal(test.Clock.UtcNow.AddHours(2), result.Value.GrantExpiresAt);
        Assert.Equal(2 * 3600, result.Value.RemainingSeconds);
        Assert.Equal("reviewer@example.test", result.Value.DeciderEmail);
        test.Audit.Verify(
            audit => audit.RecordAsync(
                It.Is<AuditEntry>(entry => entry.Action == AuditAction.AccessApproved
                    && entry.ActorUserId == Reviewer
                    && entry.TargetUserId == Requester
                    && entry.Details == "Support (2h)"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Approve_OwnRequest_ReturnsSelfReview()
    {
        var request = await test.RequestAsync(AuditorRole, requester: WeakReviewer);

        var result = await test.ApproveHandler().HandleAsync(
            ApproveCommand(request.Id, 4, WeakReviewer), CancellationToken.None);

        Assert.Equal(ErrorCodes.SelfReview, result.Code);
    }

    [Fact]
    public async Task Approve_MoreHoursThanRequested_IsRejected()
    {
        var request = await test.RequestAsync(SupportRole, 4);

        var result = await test.ApproveHandler().HandleAsync(ApproveCommand(request.Id, 5), CancellationToken.None);

        Assert.Equal(ErrorKind.Validation, result.Kind);
        Assert.Equal(AccessRequestStatus.Pending, (await test.ReloadAsync(request.Id)).Status);
    }

    [Fact]
    public async Task Approve_ReviewerWithoutAllRolePermissions_IsForbiddenAsPrivilegeEscalation()
    {
        var request = await test.RequestAsync(SupportRole);

        var weak = await test.ApproveHandler().HandleAsync(ApproveCommand(request.Id, 4, WeakReviewer), CancellationToken.None);
        Assert.Equal(ErrorKind.Forbidden, weak.Kind);
        Assert.Equal(ErrorCodes.PrivilegeEscalation, weak.Code);
        Assert.Equal(AccessRequestStatus.Pending, (await test.ReloadAsync(request.Id)).Status);

        var admin = await test.ApproveHandler().HandleAsync(ApproveCommand(request.Id, 4, AdminUser), CancellationToken.None);
        Assert.True(admin.IsSuccess);
    }

    [Fact]
    public async Task Approve_WithPermissionHeldOnlyThroughATemporaryGrant_IsForbidden()
    {
        await test.GrantAsync(AuditorRole, requester: WeakReviewer);
        Assert.Contains(Permissions.AuditRead, (await test.PermissionsOfAsync(WeakReviewer)).Permissions);
        var request = await test.RequestAsync(AuditorRole);

        var result = await test.ApproveHandler().HandleAsync(
            ApproveCommand(request.Id, 4, WeakReviewer), CancellationToken.None);

        Assert.Equal(ErrorCodes.PrivilegeEscalation, result.Code);
        Assert.Equal(AccessRequestStatus.Pending, (await test.ReloadAsync(request.Id)).Status);
        test.Audit.Verify(
            audit => audit.RecordAsync(
                It.Is<AuditEntry>(entry =>
                    entry.Action == AuditAction.PrivilegeEscalationBlocked
                    && entry.ActorUserId == WeakReviewer
                    && entry.TargetUserId == Requester
                    && entry.Details == "operation access_request.approve; missing audit.read"
                    && !entry.Succeeded),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Approve_WithAnExpiredTemporaryGrant_IsForbidden()
    {
        await test.GrantAsync(AuditorRole, 1, requester: WeakReviewer);
        test.Clock.Advance(TimeSpan.FromHours(2));
        var request = await test.RequestAsync(AuditorRole);

        var result = await test.ApproveHandler().HandleAsync(
            ApproveCommand(request.Id, 4, WeakReviewer), CancellationToken.None);

        Assert.Equal(ErrorCodes.PrivilegeEscalation, result.Code);
    }

    [Fact]
    public async Task Approve_ByAPermanentHolderOfEveryPermission_Succeeds()
    {
        await test.GrantAsync(AuditorRole, requester: WeakReviewer);
        var request = await test.RequestAsync(AuditorRole);

        var result = await test.ApproveHandler().HandleAsync(ApproveCommand(request.Id, 4), CancellationToken.None);

        Assert.True(result.IsSuccess);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Create_AfterAnOverdueRequest_ExpiresItAndOpensANewOne(bool granted)
    {
        var now = test.Clock.UtcNow;
        var overdue = granted
            ? Granted(Requester, SupportRole, "Support", now.AddHours(-3), 2)
            : Pending(Requester, SupportRole, "Support", now.AddHours(-PendingHours));
        var otherRole = Pending(Requester, BillingRole, "Billing", now.AddHours(-PendingHours));
        var otherUser = Pending(WeakReviewer, SupportRole, "Support", now.AddHours(-PendingHours));
        test.AddRaw(overdue);
        test.AddRaw(otherRole);
        test.AddRaw(otherUser);

        var created = await test.RequestAsync(SupportRole);

        var expired = await test.ReloadAsync(overdue.Id);
        Assert.Equal(AccessRequestStatus.Expired, expired.Status);
        Assert.Equal(granted ? overdue.GrantExpiresAt : now, expired.EndedAt);
        Assert.Equal(AccessRequestStatus.Pending, (await test.ReloadAsync(created.Id)).Status);
        Assert.Equal(AccessRequestStatus.Pending, (await test.ReloadAsync(otherRole.Id)).Status);
        Assert.Equal(AccessRequestStatus.Pending, (await test.ReloadAsync(otherUser.Id)).Status);
        Assert.Equal(granted ? 1 : 0, await test.TokenVersionAsync(Requester));
        Assert.Equal(granted ? [$"invalidate {Requester}"] : [], test.SessionEvents);
        test.Audit.Verify(
            audit => audit.RecordAsync(
                It.Is<AuditEntry>(entry => entry.Action == AuditAction.AccessExpired
                    && entry.ActorUserId == null
                    && entry.TargetUserId == Requester
                    && entry.Details == "Support (2h)"
                    && entry.Succeeded),
                It.IsAny<CancellationToken>()),
            Times.Once);
        Assert.Equal(0, test.RequesterLock.Count);
    }

    [Fact]
    public async Task Approve_Twice_ReturnsRequestNotPending()
    {
        var request = await test.RequestAsync(SupportRole);

        await test.ApproveHandler().HandleAsync(ApproveCommand(request.Id, 4), CancellationToken.None);
        var second = await test.ApproveHandler().HandleAsync(ApproveCommand(request.Id, 4, AdminUser), CancellationToken.None);

        Assert.Equal(ErrorCodes.RequestNotPending, second.Code);
    }

    [Fact]
    public async Task Approve_ConcurrentDecisions_OnlyOneSucceeds()
    {
        var request = await test.RequestAsync(SupportRole);
        using var first = test.Root.CreateScope();
        using var second = test.Root.CreateScope();

        var firstHandler = test.ApproveHandler(first.ServiceProvider);
        var secondHandler = test.DenyHandler(second.ServiceProvider);
        var stale = await second.ServiceProvider.GetRequiredService<IAccessRequestRepository>()
            .GetAsync(request.Id, CancellationToken.None);
        Assert.Equal(AccessRequestStatus.Pending, stale!.Status);

        var approved = await firstHandler.HandleAsync(ApproveCommand(request.Id, 4), CancellationToken.None);
        var denied = await secondHandler.HandleAsync(DenyCommand(request.Id, "Not needed", AdminUser), CancellationToken.None);

        Assert.True(approved.IsSuccess);
        Assert.Equal(ErrorCodes.RequestNotPending, denied.Code);
        Assert.Equal(AccessRequestStatus.Approved, (await test.ReloadAsync(request.Id)).Status);
    }

    [Fact]
    public async Task Approve_AfterPendingWindow_ReturnsRequestNotPending()
    {
        var request = await test.RequestAsync(SupportRole);
        test.Clock.Advance(TimeSpan.FromHours(PendingHours));

        var result = await test.ApproveHandler().HandleAsync(ApproveCommand(request.Id, 4), CancellationToken.None);

        Assert.Equal(ErrorCodes.RequestNotPending, result.Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("no")]
    public async Task Deny_RequiresNote(string note)
    {
        var request = await test.RequestAsync(SupportRole);

        var result = await test.DenyHandler().HandleAsync(DenyCommand(request.Id, note), CancellationToken.None);

        Assert.Equal(ErrorKind.Validation, result.Kind);
        Assert.Equal(AccessRequestStatus.Pending, (await test.ReloadAsync(request.Id)).Status);
    }

    [Fact]
    public async Task Deny_WithNote_IsDenied()
    {
        var request = await test.RequestAsync(SupportRole);

        var result = await test.DenyHandler().HandleAsync(DenyCommand(request.Id, "Use the shared runbook"), CancellationToken.None);

        Assert.Equal(AccessRequestStatus.Denied, result.Value!.Status);
        Assert.Equal("Use the shared runbook", result.Value.DecisionNote);
    }

    [Fact]
    public async Task Cancel_ByOwner_WhenPending_IsCancelled()
    {
        var request = await test.RequestAsync(SupportRole);

        var result = await test.CancelHandler().HandleAsync(CancelCommand(request.Id), CancellationToken.None);

        Assert.Equal(AccessRequestStatus.Cancelled, result.Value!.Status);
    }

    [Fact]
    public async Task Cancel_ByAnotherUser_ReturnsNotFound()
    {
        var request = await test.RequestAsync(SupportRole);

        var result = await test.CancelHandler().HandleAsync(CancelCommand(request.Id, Reviewer), CancellationToken.None);

        Assert.Equal(ErrorKind.NotFound, result.Kind);
        Assert.Equal(AccessRequestStatus.Pending, (await test.ReloadAsync(request.Id)).Status);
    }

    [Fact]
    public async Task Cancel_WhenNotPending_ReturnsRequestNotPending()
    {
        var grant = await test.GrantAsync(SupportRole);

        var result = await test.CancelHandler().HandleAsync(CancelCommand(grant.Id), CancellationToken.None);

        Assert.Equal(ErrorCodes.RequestNotPending, result.Code);
    }

    [Fact]
    public async Task Cancel_MissingRequest_ReturnsNotFound()
    {
        var result = await test.CancelHandler().HandleAsync(CancelCommand(Guid.NewGuid()), CancellationToken.None);

        Assert.Equal(ErrorKind.NotFound, result.Kind);
    }

    [Fact]
    public async Task Revoke_InactiveGrant_ReturnsRequestNotPending()
    {
        var request = await test.RequestAsync(SupportRole);

        var result = await test.RevokeHandler().HandleAsync(RevokeCommand(request.Id), CancellationToken.None);

        Assert.Equal(ErrorCodes.RequestNotPending, result.Code);
    }
}
