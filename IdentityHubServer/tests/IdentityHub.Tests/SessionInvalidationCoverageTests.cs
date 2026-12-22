using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.AccessRequest.Handler;
using IdentityHub.Application.Features.Auth.Handler;
using IdentityHub.Application.Features.Operations.Handler;
using IdentityHub.Application.Features.Role.Handler;
using IdentityHub.Application.Features.Session.Handler;
using IdentityHub.Application.Features.TwoFactor.Commands;
using IdentityHub.Application.Features.TwoFactor.Handler;
using IdentityHub.Application.Features.Users.Handler;
using IdentityHub.Application.Dtos;
using Moq;
using static IdentityHub.Tests.AccessRequestTestContext;

namespace IdentityHub.Tests;

public class SessionInvalidationCoverageTests
{
    [Theory]
    [InlineData(typeof(ChangePasswordCommandHandler), true)]
    [InlineData(typeof(ResetPasswordCommandHandler), true)]
    [InlineData(typeof(SetUserStatusCommandHandler), true)]
    [InlineData(typeof(AssignRoleCommandHandler), true)]
    [InlineData(typeof(RemoveRoleCommandHandler), true)]
    [InlineData(typeof(SetRolePermissionsCommandHandler), true)]
    [InlineData(typeof(UpdateRoleCommandHandler), true)]
    [InlineData(typeof(DeleteRoleCommandHandler), true)]
    [InlineData(typeof(DisableTwoFactorCommandHandler), true)]
    [InlineData(typeof(RegenerateRecoveryCodesCommandHandler), true)]
    [InlineData(typeof(ApproveAccessRequestCommandHandler), true)]
    [InlineData(typeof(RevokeAccessGrantCommandHandler), true)]
    [InlineData(typeof(RevokeAllSessionsCommandHandler), true)]
    [InlineData(typeof(EnableTwoFactorCommandHandler), false)]
    [InlineData(typeof(LogoutCommandHandler), false)]
    [InlineData(typeof(RevokeSessionCommandHandler), false)]
    [InlineData(typeof(RevokeOtherSessionsCommandHandler), false)]
    public void HandlersThatEndAccess_InvalidateTheCachedSession(Type handler, bool changesVersion)
    {
        var dependencies = handler.GetConstructors().Single().GetParameters().Select(item => item.ParameterType).ToList();

        Assert.Contains(typeof(ISessionInvalidator), dependencies);
        Assert.Equal(changesVersion, dependencies.Contains(typeof(ITokenVersionService)));
    }

    [Fact]
    public async Task TemporaryAccess_ChangesTheVersionWhenGrantedAndWhenRevoked()
    {
        using var test = new AccessRequestTestContext();
        var granted = await test.GrantAsync(SupportRole);
        string[] expected = [$"increment {Requester}", $"invalidate {Requester}"];

        Assert.Equal(expected, test.SessionEvents);

        await test.RevokeHandler().HandleAsync(RevokeCommand(granted.Id), CancellationToken.None);

        Assert.Equal([.. expected, .. expected], test.SessionEvents);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RecoveryCodes_ChangeTheVersionOnlyWhenRegenerated(bool validCode)
    {
        var twoFactorService = new Mock<ITwoFactorService>();
        twoFactorService.Setup(service => service.GetTwoFactorStatusAsync("user-1")).ReturnsAsync(new TwoFactorStatusDto(true, 1));
        twoFactorService.Setup(service => service.VerifyTwoFactorCodeAsync(
                "user-1", "123456", It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(validCode ? Result.Success() : Result.Failure(ErrorKind.Validation, "Invalid verification code.", ErrorCodes.InvalidTwoFactorCode));
        twoFactorService.Setup(service => service.GenerateRecoveryCodesAsync("user-1")).ReturnsAsync(["code"]);
        var audit = new Mock<IAuditService>();
        var events = new List<string>();
        var fakes = new SessionFakes(events.Add);

        await new RegenerateRecoveryCodesCommandHandler(
            twoFactorService.Object, Mock.Of<IRefreshTokenRepository>(), fakes, fakes,
            new FakeAuditedTransaction(audit.Object), Mock.Of<IAuditFailureRecorder>())
            .HandleAsync(
                new RegenerateRecoveryCodesCommand("user-1", Guid.NewGuid(), "123456", null, null), CancellationToken.None);

        Assert.Equal(validCode ? ["increment user-1", "invalidate user-1"] : Array.Empty<string>(), events);
    }
}
