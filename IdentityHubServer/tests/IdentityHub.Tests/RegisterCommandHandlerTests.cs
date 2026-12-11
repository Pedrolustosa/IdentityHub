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

    private RegisterCommandHandler CreateHandler() => new(identity.Object);

    [Theory]
    [InlineData(UserRole.User, "User")]
    [InlineData(UserRole.Admin, "Admin")]
    public async Task Register_CreatesUserWithTheChosenRole(UserRole role, string roleName)
    {
        var user = TestData.User();

        identity.Setup(service => service.CreateUserAsync(
                "Test User", "test@identityhub.dev", "+5581999999999", "Password1", roleName))
            .ReturnsAsync(Result<UserDto>.Success(user));

        var command = new RegisterCommand("Test User", "test@identityhub.dev", "+5581999999999", "Password1", role);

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

        var command = new RegisterCommand("Test User", "test@identityhub.dev", null, "Password1", UserRole.User);

        var result = await CreateHandler().HandleAsync(command, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorKind.Conflict, result.Kind);
    }
}
