using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Users.Commands;
using IdentityHub.Application.Features.Users.Handler;
using Moq;

namespace IdentityHub.Tests;

public class UpdateProfileCommandHandlerTests
{
    private readonly Mock<IAccountService> accountService = new();
    private readonly Mock<IProfileService> profileService = new();
    private readonly Mock<IAuditService> audit = new();

    private UpdateProfileCommandHandler CreateHandler() =>
        new(accountService.Object, profileService.Object, new FakeAuditedTransaction(audit.Object));

    [Fact]
    public async Task UpdateProfile_UpdatesNameAndPhoneOnly()
    {
        var user = TestData.User();
        profileService.Setup(service => service.UpdateProfileAsync("user-1", "New Name", "+5581988888888"))
            .ReturnsAsync(Result<UserDto>.Success(user));

        var result = await CreateHandler().HandleAsync(
            new UpdateProfileCommand("user-1", "New Name", "+5581988888888", null, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.DoesNotContain(
            typeof(UpdateProfileCommandHandler).GetConstructors().Single().GetParameters(),
            parameter => parameter.ParameterType == typeof(ICredentialService));
    }
}
