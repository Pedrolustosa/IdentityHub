using IdentityHub.Application.Common;
using IdentityHub.Infrastructure.Telemetry;
using static IdentityHub.Tests.AccessRequestTestContext;

namespace IdentityHub.Tests;

public sealed class AccessRequestMetricsTests : IDisposable
{
    private readonly AccessRequestTestContext test = new();

    [Fact]
    public async Task FailedTwoFactorVerification_IsCountedOnce()
    {
        var result = await test.Identity.VerifyAuthenticatorOrRecoveryAsync(
            Requester, "WRONG-RECOVERY", "POST /test", null, null);

        Assert.Equal(ErrorCodes.InvalidTwoFactorCode, result.Code);
        test.Telemetry.Single(MetricNames.TwoFactorFailures);
    }

    [Fact]
    public async Task FailedPasswordVerification_IsNotATwoFactorFailure()
    {
        var result = await test.Identity.VerifyCurrentPasswordAsync(Requester, "Wrong-Password-1", "POST /test", null, null);

        Assert.Equal(ErrorCodes.InvalidPassword, result.Code);
        Assert.Empty(test.Telemetry.Of(MetricNames.TwoFactorFailures));
    }

    public void Dispose() => test.Dispose();

    [Fact]
    public async Task Create_RecordsOneCreatedEvent()
    {
        var result = await test.CreateHandler().HandleAsync(CreateCommand(SupportRole, 4), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(["created"], Events());
    }

    [Fact]
    public async Task RejectedCreate_RecordsNothing()
    {
        var result = await test.CreateHandler().HandleAsync(CreateCommand(OpsRole, 4), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Empty(Events());
    }

    [Fact]
    public async Task Approve_RecordsOneApprovedEvent()
    {
        var request = await test.RequestAsync(SupportRole);

        var result = await test.ApproveHandler().HandleAsync(ApproveCommand(request.Id, 4), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(["created", "approved"], Events());
        Assert.Empty(test.Telemetry.Of(MetricNames.PrivilegeEscalationBlocked));
    }

    [Fact]
    public async Task Approve_WithoutTheRolePermissions_RecordsOneBlockedEscalationAndNoApproval()
    {
        var request = await test.RequestAsync(SupportRole);

        var result = await test.ApproveHandler().HandleAsync(
            ApproveCommand(request.Id, 4, WeakReviewer), CancellationToken.None);

        Assert.Equal(ErrorCodes.InsufficientPrivileges, result.Code);
        Assert.Equal(["created"], Events());
        Assert.Equal(
            "approve_access_request",
            test.Telemetry.Single(MetricNames.PrivilegeEscalationBlocked).Tag(MetricNames.OperationTag));
    }

    [Fact]
    public async Task Deny_RecordsOneDeniedEvent()
    {
        var request = await test.RequestAsync(SupportRole);

        await test.DenyHandler().HandleAsync(DenyCommand(request.Id, "Use the shared runbook"), CancellationToken.None);

        Assert.Equal(["created", "denied"], Events());
    }

    [Fact]
    public async Task DenyWithoutNote_RecordsNoDenial()
    {
        var request = await test.RequestAsync(SupportRole);

        await test.DenyHandler().HandleAsync(DenyCommand(request.Id, " "), CancellationToken.None);

        Assert.Equal(["created"], Events());
    }

    [Fact]
    public async Task Cancel_RecordsOneCancelledEvent()
    {
        var request = await test.RequestAsync(SupportRole);

        await test.CancelHandler().HandleAsync(CancelCommand(request.Id), CancellationToken.None);
        await test.CancelHandler().HandleAsync(CancelCommand(request.Id), CancellationToken.None);

        Assert.Equal(["created", "cancelled"], Events());
    }

    [Fact]
    public async Task Revoke_RecordsOneRevokedEvent()
    {
        var grant = await test.GrantAsync(SupportRole);

        await test.RevokeHandler().HandleAsync(RevokeCommand(grant.Id), CancellationToken.None);
        await test.RevokeHandler().HandleAsync(RevokeCommand(grant.Id), CancellationToken.None);

        Assert.Equal(["created", "approved", "revoked"], Events());
    }

    private List<string?> Events() =>
        test.Telemetry.Of(MetricNames.AccessRequests).Select(item => item.Tag(MetricNames.EventTag)).ToList();
}
