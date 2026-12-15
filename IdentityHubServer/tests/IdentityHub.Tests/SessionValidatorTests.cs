using IdentityHub.Application.Abstractions;
using IdentityHub.Infrastructure.Sessions;
using IdentityHub.Infrastructure.Settings;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace IdentityHub.Tests;

public sealed class SessionValidatorTests : IDisposable
{
    private const string User = "user-1";
    private static readonly Guid Session = Guid.NewGuid();
    private static readonly SessionState Active = new(true, 3, true);

    private readonly MemoryCache memory = new(new MemoryCacheOptions());
    private readonly CountingReader reader = new();
    private SessionStateCache? cache;

    public void Dispose() => memory.Dispose();

    private SessionValidator Create(int cacheSeconds = 15, bool enabled = true)
    {
        var options = Options.Create(new SessionValidationSettings { Enabled = enabled, CacheSeconds = cacheSeconds });
        cache ??= new SessionStateCache(memory, options, Options.Create(new JwtSettings()));

        return new SessionValidator(reader, cache, options, NullLogger<SessionValidator>.Instance);
    }

    private static Task<SessionValidationResult> ValidateAsync(
        SessionValidator validator, int? version = 3, Guid? session = null, string user = User) =>
        validator.ValidateAsync(user, session ?? Session, version, CancellationToken.None);

    [Theory]
    [InlineData(true, 3, true, SessionValidationResult.Valid)]
    [InlineData(true, 3, false, SessionValidationResult.SessionRevoked)]
    [InlineData(false, 3, true, SessionValidationResult.SessionRevoked)]
    [InlineData(false, 4, false, SessionValidationResult.SessionRevoked)]
    [InlineData(true, 4, true, SessionValidationResult.TokenOutdated)]
    [InlineData(true, 2, true, SessionValidationResult.TokenOutdated)]
    [InlineData(true, 4, false, SessionValidationResult.TokenOutdated)]
    public async Task Validate_ComparesTheTokenWithTheStoredState(
        bool isActive, int currentVersion, bool hasSession, SessionValidationResult expected)
    {
        reader.Read = () => new SessionState(isActive, currentVersion, hasSession);

        Assert.Equal(expected, await ValidateAsync(Create()));
    }

    [Fact]
    public async Task Validate_WithoutVersionSessionOrUser_IsOutdatedWithoutReading()
    {
        var validator = Create();

        Assert.Equal(SessionValidationResult.TokenOutdated, await ValidateAsync(validator, version: null));
        Assert.Equal(SessionValidationResult.TokenOutdated, await validator.ValidateAsync(User, null, 3, CancellationToken.None));
        Assert.Equal(SessionValidationResult.TokenOutdated, await ValidateAsync(validator, user: ""));
        Assert.Equal(0, reader.Calls);
    }

    [Fact]
    public async Task Validate_ReaderFailure_IsUnavailableAndNotCached()
    {
        var validator = Create();
        reader.Read = () => throw new InvalidOperationException("fictitious failure");

        Assert.Equal(SessionValidationResult.Unavailable, await ValidateAsync(validator));

        reader.Read = () => Active;

        Assert.Equal(SessionValidationResult.Valid, await ValidateAsync(validator));
        Assert.Equal(2, reader.Calls);
    }

    [Fact]
    public async Task Validate_WhenDisabled_AcceptsWithoutReading()
    {
        Assert.Equal(SessionValidationResult.Valid, await ValidateAsync(Create(enabled: false), version: null));
        Assert.Equal(0, reader.Calls);
    }

    [Theory]
    [InlineData(15, 1)]
    [InlineData(0, 20)]
    public async Task Validate_RepeatedRequests_ReadAccordingToTheCacheSetting(int cacheSeconds, int expectedReads)
    {
        for (var index = 0; index < 20; index++)
        {
            Assert.Equal(SessionValidationResult.Valid, await ValidateAsync(Create(cacheSeconds)));
        }

        Assert.Equal(expectedReads, reader.Calls);
    }

    [Fact]
    public async Task Validate_ActiveState_IsReadAgainAfterTheCacheWindow()
    {
        Assert.Equal(SessionValidationResult.Valid, await ValidateAsync(Create(1)));
        reader.Read = () => Active with { HasActiveSession = false };
        await Task.Delay(1200);

        Assert.Equal(SessionValidationResult.SessionRevoked, await ValidateAsync(Create(1)));

        await Task.Delay(1200);

        Assert.Equal(SessionValidationResult.SessionRevoked, await ValidateAsync(Create(1)));
        Assert.Equal(2, reader.Calls);
    }

    [Fact]
    public async Task Validate_TokenNewerThanTheCachedVersion_ReadsAgain()
    {
        var validator = Create();
        await ValidateAsync(validator);
        reader.Read = () => Active with { TokenVersion = 4 };

        Assert.Equal(SessionValidationResult.Valid, await ValidateAsync(validator, version: 4));
        Assert.Equal(SessionValidationResult.TokenOutdated, await ValidateAsync(validator));
        Assert.Equal(2, reader.Calls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Invalidate_ForcesANewRead(bool bySession)
    {
        var validator = Create();
        await ValidateAsync(validator);
        reader.Read = () => Active with { HasActiveSession = false };

        if (bySession)
        {
            cache!.InvalidateSession(Session);
        }
        else
        {
            cache!.InvalidateUser(User);
        }

        Assert.Equal(SessionValidationResult.SessionRevoked, await ValidateAsync(validator));
        Assert.Equal(2, reader.Calls);
    }

    [Fact]
    public async Task InvalidateUser_KeepsOtherUsersCached()
    {
        var validator = Create();
        var other = Guid.NewGuid();
        await ValidateAsync(validator);
        await ValidateAsync(validator, session: other, user: "user-2");

        cache!.InvalidateUser(User);
        await ValidateAsync(validator, session: other, user: "user-2");

        Assert.Equal(2, reader.Calls);
    }

    [Fact]
    public async Task Invalidate_DuringARead_DoesNotKeepTheOldState()
    {
        var validator = Create();
        reader.Read = () =>
        {
            cache!.InvalidateUser(User);
            return Active;
        };
        await ValidateAsync(validator);
        reader.Read = () => Active with { HasActiveSession = false };

        Assert.Equal(SessionValidationResult.SessionRevoked, await ValidateAsync(validator));
    }

    private sealed class CountingReader : ISessionStateReader
    {
        public int Calls { get; private set; }

        public Func<SessionState> Read { get; set; } = () => Active;

        public Task<SessionState> ReadAsync(string userId, Guid sessionId, CancellationToken cancellationToken)
        {
            Calls++;

            return Task.FromResult(Read());
        }
    }
}
