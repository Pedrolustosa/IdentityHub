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
    private readonly Mock<IAccountService> accountService = new();
    private readonly Mock<ICredentialService> credentialService = new();
    private readonly Mock<IAuditService> audit = new();
    private readonly Mock<IRegistrationPolicy> policy = new();

    public RegisterCommandHandlerTests()
    {
        policy.Setup(item => item.SelfAssignableRoles).Returns(["User", "Partner"]);
        policy.Setup(item => item.PublicEnabled).Returns(true);
    }

    private readonly Mock<IEmailDispatcher> emails = new();

    private RegisterCommandHandler CreateHandler() => new(accountService.Object, credentialService.Object, policy.Object, emails.Object, audit.Object);

    [Theory]
    [InlineData("User", "User")]
    [InlineData("partner", "Partner")]
    public async Task Register_CreatesUserWithTheChosenRole(string role, string roleName)
    {
        var user = TestData.User();

        accountService.Setup(service => service.CreateUserAsync(
                "Test User", "test@identityhub.dev", "+5581999999999", "Password1", roleName))
            .ReturnsAsync(Result<UserDto>.Success(user));

        var command = new RegisterCommand("Test User", "test@identityhub.dev", "+5581999999999", "Password1", role, null, null);

        var result = await CreateHandler().HandleAsync(command, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(user, result.Value!.User);
        accountService.Verify(service => service.CreateUserAsync(
            "Test User", "test@identityhub.dev", "+5581999999999", "Password1", roleName), Times.Once);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Register_WhenPublicRegistrationIsClosed_IsForbiddenBeforeAnyLookupOrAudit(bool requireConfirmation)
    {
        policy.Setup(item => item.PublicEnabled).Returns(false);
        policy.Setup(item => item.RequireEmailConfirmation).Returns(requireConfirmation);

        var result = await CreateHandler().HandleAsync(
            new RegisterCommand("Test User", "test@identityhub.dev", null, "Password1", "User", null, null),
            CancellationToken.None);

        Assert.Equal(ErrorKind.Forbidden, result.Kind);
        Assert.Equal(ErrorCodes.RegistrationClosed, result.Code);
        Assert.Equal(RegisterCommandHandler.ClosedMessage, result.Error);
        accountService.VerifyNoOtherCalls();
        credentialService.VerifyNoOtherCalls();
        audit.VerifyNoOtherCalls();
        emails.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("Support")]
    [InlineData("")]
    public async Task Register_WithARoleOutsideThePolicy_IsForbiddenAndCreatesNothing(string role)
    {
        var result = await CreateHandler().HandleAsync(
            new RegisterCommand("Test User", "test@identityhub.dev", null, "Password1", role, null, null),
            CancellationToken.None);

        Assert.Equal(ErrorKind.Forbidden, result.Kind);
        Assert.Equal(ErrorCodes.RoleNotAllowed, result.Code);
        accountService.VerifyNoOtherCalls();
        credentialService.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Register_WhenEmailAlreadyExists_ReturnsConflict()
    {
        accountService.Setup(service => service.CreateUserAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(Result<UserDto>.Failure(ErrorKind.Conflict, "Email already registered.", ErrorCodes.RegistrationConflict));

        var command = new RegisterCommand("Test User", "test@identityhub.dev", null, "Password1", "User", null, null);

        var result = await CreateHandler().HandleAsync(command, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorKind.Conflict, result.Kind);
    }

    [Fact]
    public async Task Register_WhenAuditServiceThrows_StillSucceeds()
    {
        var created = new UserDto("user-1", "Test User", "test@identityhub.dev", null, ["User"]);
        accountService.Setup(service => service.CreateUserAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(Result<UserDto>.Success(created));
        audit.Setup(service => service.RecordAsync(It.IsAny<AuditEntry>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Audit storage unavailable."));

        var result = await CreateHandler().HandleAsync(
            new RegisterCommand("Test User", "test@identityhub.dev", null, "Password1", "User", null, null),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("user-1", result.Value!.User!.Id);
    }

    [Fact]
    public async Task Register_RecordsRegisterWithTheChosenRole()
    {
        var created = new UserDto("user-1", "Test User", "test@identityhub.dev", null, ["Partner"]);
        accountService.Setup(service => service.CreateUserAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(Result<UserDto>.Success(created));

        await CreateHandler().HandleAsync(
            new RegisterCommand("Test User", "test@identityhub.dev", null, "Password1", "Partner", null, null),
            CancellationToken.None);

        audit.Verify(
            service => service.RecordAsync(
                It.Is<AuditEntry>(entry =>
                    entry.Action == AuditAction.Register
                    && entry.ActorUserId == "user-1"
                    && entry.Details == "Partner"
                    && !entry.ToString().Contains("Password1")),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }
}
