using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Application.Features.Auth.Handler;
using IdentityHub.Domain.Enums;
using Moq;
using IdentityHub.Infrastructure.Telemetry;

namespace IdentityHub.Tests;

public class ChangePasswordCommandHandlerTests : IDisposable
{
    private readonly MetricCollector telemetry = new();

    private const string Current = "Current-Value-1";
    private const string Next = "Another-Value-2";

    private readonly Mock<ICredentialService> credentialService = new();
    private readonly Mock<IRefreshTokenRepository> refreshTokens = new();
    private readonly Mock<IAuditService> audit = new();
    private readonly List<AuditEntry> recorded = [];

    public ChangePasswordCommandHandlerTests()
    {
        audit.Setup(service => service.RecordAsync(It.IsAny<AuditEntry>(), It.IsAny<CancellationToken>()))
            .Callback((AuditEntry entry, CancellationToken _) => recorded.Add(entry));
        credentialService.Setup(service => service.VerifyCurrentPasswordAsync(
                "user-1", Current, It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());
    }

    private Task<Result<Unit>> HandleAsync(string current, string next) =>
        new ChangePasswordCommandHandler(
            credentialService.Object, refreshTokens.Object, new SessionFakes(), new SessionFakes(), new SessionFakes(), new SessionFakes(),
            new FakeAuditedTransaction(audit.Object), new AuditFailureRecorder(audit.Object), telemetry.Metrics).HandleAsync(
            new ChangePasswordCommand("user-1", current, next, null, null), CancellationToken.None);

    private void AssertAudited(bool succeeded)
    {
        var entry = Assert.Single(recorded);
        Assert.Equal(AuditAction.PasswordChanged, entry.Action);
        Assert.Equal(succeeded, entry.Succeeded);
        Assert.DoesNotContain(Current, entry.ToString());
        Assert.DoesNotContain(Next, entry.ToString());
    }

    [Fact]
    public async Task Success_RevokesEverySession()
    {
        credentialService.Setup(service => service.ChangePasswordAsync("user-1", Current, Next)).ReturnsAsync(Result.Success());

        Assert.True((await HandleAsync(Current, Next)).IsSuccess);

        refreshTokens.Verify(item => item.RevokeAllForUserAsync("user-1", It.IsAny<CancellationToken>()), Times.Once);
        refreshTokens.Verify(item => item.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        AssertAudited(true);
        Assert.Equal("change", telemetry.Single(MetricNames.PasswordChanges).Tag(MetricNames.SourceTag));
    }

    [Fact]
    public async Task SamePassword_IsRejectedBeforeReachingIdentity()
    {
        var result = await HandleAsync(Current, Current);

        Assert.Equal(ErrorKind.Validation, result.Kind);
        Assert.Equal(ErrorCodes.PasswordUnchanged, result.Code);
        credentialService.Verify(
            service => service.VerifyCurrentPasswordAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
        refreshTokens.VerifyNoOtherCalls();
        AssertAudited(false);
    }

    [Fact]
    public async Task WrongCurrentPassword_KeepsTheSessions()
    {
        credentialService.Setup(service => service.VerifyCurrentPasswordAsync(
                "user-1", Current, It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure(ErrorKind.Validation, "Incorrect password.", ErrorCodes.InvalidPassword));

        Assert.Equal(ErrorCodes.InvalidPassword, (await HandleAsync(Current, Next)).Code);

        refreshTokens.VerifyNoOtherCalls();
        AssertAudited(false);
        Assert.Empty(telemetry.Of(MetricNames.PasswordChanges));
    }

    public void Dispose() => telemetry.Dispose();
}
