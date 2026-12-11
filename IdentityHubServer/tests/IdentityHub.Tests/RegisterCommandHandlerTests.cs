using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Application.Features.Auth.Handler;
using IdentityHub.Domain.Enums;
using Moq;

namespace IdentityHub.Tests;

public class RegisterCommandHandlerTests
{
    private readonly Mock<IIdentityService> identity = new();
    private readonly Mock<IAuditService> audit = new();

    private RegisterCommandHandler CreateHandler() => new(identity.Object, audit.Object);

    [Theory]
    [InlineData(UserRole.User, "User")]
    [InlineData(UserRole.Admin, "Admin")]
    public async Task Register_CreatesUserWithTheChosenRole(UserRole role, string roleName)
    {
        var user = TestData.User();

        identity.Setup(service => service.CreateUserAsync(
                "Test User", "test@identityhub.dev", "+5581999999999", "Password1", roleName))
            .ReturnsAsync(Result<UserDto>.Success(user));

        var command = new RegisterCommand("Test User", "test@identityhub.dev", "+5581999999999", "Password1", role, null, null);

        var result = await CreateHandler().HandleAsync(command, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(user, result.Value);
        identity.Verify(service => service.CreateUserAsync(
            "Test User", "test@identityhub.dev", "+5581999999999", "Password1", roleName), Times.Once);
    }

    [Fact]
    public async Task Register_WhenEmailAlreadyExists_ReturnsConflict()
    {
        identity.Setup(service => service.CreateUserAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(Result<UserDto>.Failure(ErrorKind.Conflict, "Email already registered."));

        var command = new RegisterCommand("Test User", "test@identityhub.dev", null, "Password1", UserRole.User, null, null);

        var result = await CreateHandler().HandleAsync(command, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorKind.Conflict, result.Kind);
    }

    [Fact]
    public async Task Register_WhenAuditServiceThrows_StillSucceeds()
    {
        var created = new UserDto("user-1", "Test User", "test@identityhub.dev", null, ["User"]);
        identity.Setup(service => service.CreateUserAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(Result<UserDto>.Success(created));
        audit.Setup(service => service.RecordAsync(It.IsAny<AuditEntry>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Audit storage unavailable."));

        var result = await CreateHandler().HandleAsync(
            new RegisterCommand("Test User", "test@identityhub.dev", null, "Password1", UserRole.User, null, null),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("user-1", result.Value!.Id);
    }

    [Fact]
    public async Task Register_RecordsRegisterWithTheChosenRole()
    {
        var created = new UserDto("user-1", "Test User", "test@identityhub.dev", null, ["Admin"]);
        identity.Setup(service => service.CreateUserAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(Result<UserDto>.Success(created));

        await CreateHandler().HandleAsync(
            new RegisterCommand("Test User", "test@identityhub.dev", null, "Password1", UserRole.Admin, null, null),
            CancellationToken.None);

        audit.Verify(
            service => service.RecordAsync(
                It.Is<AuditEntry>(entry =>
                    entry.Action == AuditAction.Register
                    && entry.ActorUserId == "user-1"
                    && entry.Details == "Admin"
                    && !entry.ToString().Contains("Password1")),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }
}
