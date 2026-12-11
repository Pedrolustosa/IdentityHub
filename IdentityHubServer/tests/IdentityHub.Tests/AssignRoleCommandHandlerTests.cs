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

    private AssignRoleCommandHandler CreateHandler() => new(identity.Object, audit.Object);

    [Fact]
    public async Task AssignRole_RecordsRoleAssignedWithAdminAsActorAndUserAsTarget()
    {
        identity.Setup(service => service.AddToRoleAsync("user-1", "Admin")).ReturnsAsync(Result.Success());

        var result = await CreateHandler().HandleAsync(
            new AssignRoleCommand("user-1", "Admin", "admin-1", "agent", "203.0.113.10"), CancellationToken.None);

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
    public async Task AssignRole_WithInvalidRole_RecordsFailure()
    {
        var result = await CreateHandler().HandleAsync(
            new AssignRoleCommand("user-1", "Owner", "admin-1", null, null), CancellationToken.None);

        Assert.Equal(ErrorKind.Validation, result.Kind);
        audit.Verify(
            service => service.RecordAsync(
                It.Is<AuditEntry>(entry =>
                    entry.Action == AuditAction.RoleAssigned && !entry.Succeeded && entry.Details == "Owner: Validation"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }
}
