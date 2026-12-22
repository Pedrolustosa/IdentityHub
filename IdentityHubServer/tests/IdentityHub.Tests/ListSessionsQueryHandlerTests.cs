using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Features.Session.Handler;
using IdentityHub.Application.Features.Session.Query;
using IdentityHub.Domain.Entities;
using Moq;

namespace IdentityHub.Tests;

public class ListSessionsQueryHandlerTests
{
    private readonly Mock<IRefreshTokenRepository> refreshTokens = new();
    private readonly Mock<IUserAgentParser> parser = new();

    private ListSessionsQueryHandler CreateHandler() => new(refreshTokens.Object, parser.Object);

    private static RefreshToken Token(Guid sessionId, DateTime lastUsedAt) => TestEntities.RefreshToken(
        id: Guid.NewGuid(),
        userId: "user-1",
        sessionId: sessionId,
        tokenHash: IdentityHub.Domain.Security.RefreshTokenHasher.Hash(Guid.NewGuid().ToString()),
        userAgent: "agent",
        ipAddress: "203.0.113.10",
        createdAt: DateTime.UtcNow.AddDays(-1),
        lastUsedAt: lastUsedAt,
        expiresAt: DateTime.UtcNow.AddDays(6));

    [Fact]
    public async Task List_MarksCurrentSession_AndOrdersCurrentFirstThenByLastUsedDescending()
    {
        var current = Guid.NewGuid();
        var recent = Guid.NewGuid();
        var older = Guid.NewGuid();
        var now = DateTime.UtcNow;

        refreshTokens.Setup(repository => repository.GetActiveByUserAsync("user-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                Token(older, now.AddHours(-5)),
                Token(current, now.AddHours(-3)),
                Token(recent, now.AddMinutes(-1))
            ]);
        parser.Setup(item => item.GetDeviceName(It.IsAny<string?>())).Returns("Chrome · Windows");

        var result = await CreateHandler().HandleAsync(new ListSessionsQuery("user-1", current), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal([current, recent, older], result.Value.Select(session => session.SessionId));
        Assert.True(result.Value[0].IsCurrent);
        Assert.All(result.Value.Skip(1), session => Assert.False(session.IsCurrent));
        Assert.Equal("Chrome · Windows", result.Value[0].DeviceName);
    }

    [Fact]
    public async Task List_GroupsTokensOfTheSameSession_IntoOneEntry()
    {
        var sessionId = Guid.NewGuid();
        var now = DateTime.UtcNow;

        refreshTokens.Setup(repository => repository.GetActiveByUserAsync("user-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync([Token(sessionId, now.AddHours(-1)), Token(sessionId, now)]);
        parser.Setup(item => item.GetDeviceName(It.IsAny<string?>())).Returns("Firefox · Linux");

        var result = await CreateHandler().HandleAsync(new ListSessionsQuery("user-1", null), CancellationToken.None);

        var session = Assert.Single(result.Value!);
        Assert.Equal(now, session.LastUsedAt);
        Assert.Equal(DateTimeKind.Utc, session.LastUsedAt.Kind);
        Assert.False(session.IsCurrent);
    }
}
