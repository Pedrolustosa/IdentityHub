using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.Session.Commands;
using IdentityHub.Application.Features.Session.Handler;
using Moq;

namespace IdentityHub.Tests;

public class RevokeSessionCommandHandlerTests
{
    private readonly Mock<IRefreshTokenRepository> refreshTokens = new();
    private readonly Mock<IAuditService> audit = new();

    [Fact]
    public async Task Revoke_WhenSessionIsMissingOrFromAnotherUser_ReturnsNotFound()
    {
        var sessionId = Guid.NewGuid();
        refreshTokens.Setup(repository => repository.RevokeSessionAsync("user-1", sessionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var result = await new RevokeSessionCommandHandler(refreshTokens.Object, new SessionFakes(), new FakeAuditedTransaction(audit.Object)).HandleAsync(
            new RevokeSessionCommand("user-1", sessionId, null, null), CancellationToken.None);

        Assert.Equal(ErrorKind.NotFound, result.Kind);
        refreshTokens.Verify(repository => repository.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Revoke_OwnSession_RevokesAndSaves()
    {
        var sessionId = Guid.NewGuid();
        refreshTokens.Setup(repository => repository.RevokeSessionAsync("user-1", sessionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var result = await new RevokeSessionCommandHandler(refreshTokens.Object, new SessionFakes(), new FakeAuditedTransaction(audit.Object)).HandleAsync(
            new RevokeSessionCommand("user-1", sessionId, null, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        refreshTokens.Verify(repository => repository.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RevokeOthers_KeepsCurrentSession()
    {
        var current = Guid.NewGuid();

        var result = await new RevokeOtherSessionsCommandHandler(refreshTokens.Object, new SessionFakes(), new FakeAuditedTransaction(audit.Object)).HandleAsync(
            new RevokeOtherSessionsCommand("user-1", current, null, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        refreshTokens.Verify(
            repository => repository.RevokeOtherSessionsAsync("user-1", current, It.IsAny<CancellationToken>()), Times.Once);
        refreshTokens.Verify(repository => repository.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RevokeOthers_WithoutCurrentSession_ReturnsUnauthorizedAndRevokesNothing()
    {
        var result = await new RevokeOtherSessionsCommandHandler(refreshTokens.Object, new SessionFakes(), new FakeAuditedTransaction(audit.Object)).HandleAsync(
            new RevokeOtherSessionsCommand("user-1", null, null, null), CancellationToken.None);

        Assert.Equal(ErrorKind.Unauthorized, result.Kind);
        refreshTokens.Verify(
            repository => repository.RevokeOtherSessionsAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }
}
