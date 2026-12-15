using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Users.Commands;
using IdentityHub.Application.Features.Users.Handler;
using IdentityHub.Domain.Enums;
using Moq;

namespace IdentityHub.Tests;

public class AssignRoleCommandHandlerTests
{
    private readonly Mock<IIdentityService> identity = new();
    private readonly Mock<IAuditService> audit = new();

    private AssignRoleCommandHandler CreateHandler() => new(identity.Object, new SessionFakes(), new SessionFakes(), new FakeAuditedTransaction(audit.Object), new AuditFailureRecorder(audit.Object));

    [Fact]
    public async Task AssignRole_RecordsRoleAssignedWithAdminAsActorAndUserAsTarget()
    {
        identity.Setup(service => service.AddToRoleAsync("user-1", "Admin")).ReturnsAsync(Result.Success());

        var result = await CreateHandler().HandleAsync(
            new AssignRoleCommand("user-1", "Admin", "admin-1", true, "agent", "203.0.113.10"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        audit.Verify(
            service => service.RecordAsync(
                It.Is<AuditEntry>(entry =>
                    entry.Action == AuditAction.RoleAssigned
                    && entry.ActorUserId == "admin-1"
                    && entry.TargetUserId == "user-1"
                    && entry.Details == "Admin"
                    && entry.Succeeded
                    && entry.IpAddress == "203.0.113.10"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task AssignRole_WithUnknownRole_ReturnsNotFoundAndRecordsFailure()
    {
        identity.Setup(service => service.AddToRoleAsync("user-1", "Owner"))
            .ReturnsAsync(Result.Failure(ErrorKind.NotFound, "Role not found."));

        var result = await CreateHandler().HandleAsync(
            new AssignRoleCommand("user-1", "Owner", "admin-1", true, null, null), CancellationToken.None);

        Assert.Equal(ErrorKind.NotFound, result.Kind);
        audit.Verify(
            service => service.RecordAsync(
                It.Is<AuditEntry>(entry =>
                    entry.Action == AuditAction.RoleAssigned && !entry.Succeeded && entry.Details == "Owner: NotFound"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task AssignCustomRole_ByName_AddsRole()
    {
        identity.Setup(service => service.AddToRoleAsync("user-1", "Support")).ReturnsAsync(Result.Success());

        var result = await CreateHandler().HandleAsync(
            new AssignRoleCommand("user-1", "Support", "manager-1", false, null, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        identity.Verify(service => service.AddToRoleAsync("user-1", "Support"), Times.Once);
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("admin")]
    public async Task AssignAdminRole_ByNonAdmin_ReturnsAdminRoleRestricted(string role)
    {
        var result = await CreateHandler().HandleAsync(
            new AssignRoleCommand("user-1", role, "manager-1", false, null, null), CancellationToken.None);

        Assert.Equal(ErrorKind.Conflict, result.Kind);
        Assert.Equal(ErrorCodes.AdminRoleRestricted, result.Code);
        identity.Verify(service => service.AddToRoleAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }
}
