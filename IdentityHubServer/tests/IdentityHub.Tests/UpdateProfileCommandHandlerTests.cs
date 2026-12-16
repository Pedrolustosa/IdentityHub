using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Users.Commands;
using IdentityHub.Application.Features.Users.Handler;
using Moq;

namespace IdentityHub.Tests;

public class UpdateProfileCommandHandlerTests
{
    private readonly Mock<IIdentityService> identity = new();
    private readonly Mock<IAuditService> audit = new();

    private UpdateProfileCommandHandler CreateHandler() =>
        new(identity.Object, new FakeAuditedTransaction(audit.Object));

    [Fact]
    public async Task UpdateProfile_UpdatesNameAndPhoneOnly()
    {
        var user = TestData.User();
        identity.Setup(service => service.UpdateProfileAsync("user-1", "New Name", "+5581988888888"))
            .ReturnsAsync(Result<UserDto>.Success(user));

        var result = await CreateHandler().HandleAsync(
            new UpdateProfileCommand("user-1", "New Name", "+5581988888888", null, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        identity.Verify(
            service => service.ChangePasswordAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()),
            Times.Never);
    }
}
