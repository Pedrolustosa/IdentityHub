using IdentityHub.Domain.Entities;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Identity;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace IdentityHub.Tests;

public sealed class ApiKeyEntityTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 3, 1, 10, 0, 0, DateTimeKind.Utc);

    private readonly SqliteConnection connection = new("DataSource=:memory:");
    private readonly AppDbContext context;

    public ApiKeyEntityTests()
    {
        connection.Open();
        context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        context.Database.EnsureCreated();
    }

    public void Dispose()
    {
        context.Dispose();
        connection.Dispose();
    }

    [Fact]
    public void Create_WithValidData_StartsActiveAndUnused()
    {
        var id = Guid.NewGuid();

        var apiKey = ApiKey.Create(
            id, "user-1", "Deploy", "ihk_abcd", "hash", ApiKeyScope.FullAccess, Now, Now.AddDays(ApiKey.MaxLifetimeDays));

        Assert.Equal(id, apiKey.Id);
        Assert.Equal("user-1", apiKey.UserId);
        Assert.Equal("Deploy", apiKey.Name);
        Assert.Equal("ihk_abcd", apiKey.Prefix);
        Assert.Equal("hash", apiKey.KeyHash);
        Assert.Equal(ApiKeyScope.FullAccess, apiKey.Scope);
        Assert.Equal(Now, apiKey.CreatedAt);
        Assert.Equal(Now.AddDays(ApiKey.MaxLifetimeDays), apiKey.ExpiresAt);
        Assert.Null(apiKey.LastUsedAt);
        Assert.Null(apiKey.LastUsedIp);
        Assert.Null(apiKey.RevokedAt);
        Assert.True(apiKey.IsActive(Now));
        Assert.Equal(ApiKeyStatus.Active, apiKey.GetStatus(Now));
    }

    [Fact]
    public void Create_WithoutExpiration_NeverExpires()
    {
        var apiKey = ApiKey.Create(Guid.NewGuid(), "user-1", "Deploy", "ihk_abcd", "hash", ApiKeyScope.ReadOnly, Now, null);

        Assert.True(apiKey.IsActive(Now.AddYears(10)));
    }

    public static TheoryData<string> InvalidFields() =>
    [
        "id", "userId", "name-blank", "name-short", "name-long", "name-untrimmed", "prefix", "keyHash", "scope",
        "expires-before", "expires-equal", "expires-too-late"
    ];

    [Theory]
    [MemberData(nameof(InvalidFields))]
    public void Create_WithAnInvalidField_Throws(string field)
    {
        var id = field == "id" ? Guid.Empty : Guid.NewGuid();
        var userId = field == "userId" ? " " : "user-1";
        var name = field switch
        {
            "name-blank" => "   ",
            "name-short" => "ab",
            "name-long" => new string('a', ApiKey.MaxNameLength + 1),
            "name-untrimmed" => " Deploy",
            _ => "Deploy"
        };
        var prefix = field == "prefix" ? "" : "ihk_abcd";
        var keyHash = field == "keyHash" ? "" : "hash";
        var scope = field == "scope" ? (ApiKeyScope)42 : ApiKeyScope.ReadOnly;
        DateTime? expiresAt = field switch
        {
            "expires-before" => Now.AddDays(-1),
            "expires-equal" => Now,
            "expires-too-late" => Now.AddDays(ApiKey.MaxLifetimeDays).AddSeconds(1),
            _ => Now.AddDays(1)
        };

        Assert.ThrowsAny<ArgumentException>(() =>
            ApiKey.Create(id, userId, name, prefix, keyHash, scope, Now, expiresAt));
    }

    [Fact]
    public void Revoke_OnlyTheFirstTimeChangesTheKey()
    {
        var apiKey = TestApiKeys.Create(createdAt: Now);

        Assert.True(apiKey.Revoke(Now.AddMinutes(1)));
        Assert.False(apiKey.Revoke(Now.AddMinutes(2)));

        Assert.Equal(Now.AddMinutes(1), apiKey.RevokedAt);
        Assert.False(apiKey.IsActive(Now.AddMinutes(3)));
        Assert.Equal(ApiKeyStatus.Revoked, apiKey.GetStatus(Now.AddMinutes(3)));
    }

    [Fact]
    public void Revoke_AnExpiredKey_MarksItRevokedAsBefore()
    {
        var apiKey = TestApiKeys.Create(createdAt: Now.AddDays(-2), expiresAt: Now.AddDays(-1));

        Assert.Equal(ApiKeyStatus.Expired, apiKey.GetStatus(Now));
        Assert.True(apiKey.Revoke(Now));
        Assert.Equal(ApiKeyStatus.Revoked, apiKey.GetStatus(Now));
    }

    [Theory]
    [InlineData(false, null, true)]
    [InlineData(false, 60, true)]
    [InlineData(false, 0, false)]
    [InlineData(false, -60, false)]
    [InlineData(true, null, false)]
    [InlineData(true, 60, false)]
    [InlineData(true, -60, false)]
    public void IsActive_IsNotRevokedAndNotExpired(bool revoked, int? expiresInSeconds, bool active)
    {
        var apiKey = Build(revoked, expiresInSeconds);

        Assert.Equal(active, apiKey.IsActive(Now));
        Assert.Equal(active, ApiKey.ActiveAt(Now).Compile()(apiKey));
    }

    [Fact]
    public void RecordingUsage_DoesNotChangeTheState()
    {
        var apiKey = TestApiKeys.Create(scope: ApiKeyScope.ReadOnly, createdAt: Now, expiresAt: Now.AddDays(1));

        Assert.True(apiKey.TryRecordUsage(Now.AddMinutes(5), new string('1', 80)));

        Assert.Equal(Now.AddMinutes(5), apiKey.LastUsedAt);
        Assert.Equal(ApiKey.MaxIpLength, apiKey.LastUsedIp!.Length);
        Assert.True(apiKey.IsActive(Now.AddMinutes(5)));
        Assert.Null(apiKey.RevokedAt);
        Assert.Equal(ApiKeyScope.ReadOnly, apiKey.Scope);
        Assert.Equal(Now.AddDays(1), apiKey.ExpiresAt);
    }

    [Fact]
    public void State_HasNoPublicSetterNorPublicConstructor()
    {
        Assert.Equal(11, typeof(ApiKey).GetProperties().Count(property => property.CanWrite));
        Assert.All(typeof(ApiKey).GetProperties(), property => Assert.False(property.SetMethod?.IsPublic ?? false, property.Name));
        Assert.Empty(typeof(ApiKey).GetConstructors());
    }

    [Fact]
    public async Task BatchRevocation_AndTheEntity_AgreeOnWhichKeysAreActive()
    {
        AddUser("user-1");
        AddUser("user-2");
        var keys = new List<ApiKey>();

        foreach (var userId in new[] { "user-1", "user-2" })
        {
            foreach (var revoked in new[] { false, true })
            {
                foreach (var expires in new int?[] { null, 3600, 0, -3600 })
                {
                    keys.Add(Build(revoked, expires, userId, $"key {keys.Count}"));
                }
            }
        }

        context.ApiKeys.AddRange(keys);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var activeInDatabase = await context.ApiKeys.Where(ApiKey.ActiveAt(Now)).Select(key => key.Id).ToListAsync();
        Assert.Equal(
            keys.Where(key => key.IsActive(Now)).Select(key => key.Id).Order(),
            activeInDatabase.Order());

        var repository = new ApiKeyRepository(context);
        var expected = keys.Where(key => key.UserId == "user-1" && key.IsActive(Now)).Select(key => key.Id).ToList();
        var before = await SnapshotAsync();

        Assert.Equal(expected.Count, await repository.RevokeAllByUserAsync("user-1", Now, CancellationToken.None));

        var after = await SnapshotAsync();
        Assert.All(keys, key => Assert.Equal(
            expected.Contains(key.Id) ? Now : before[key.Id],
            after[key.Id]));

        Assert.Equal(
            keys.Count(key => key.UserId == "user-2" && key.IsActive(Now)),
            await repository.RevokeAllAsync(Now, CancellationToken.None));
        Assert.Empty(await context.ApiKeys.Where(ApiKey.ActiveAt(Now)).ToListAsync());
    }

    private static ApiKey Build(bool revoked, int? expiresInSeconds, string userId = "user-1", string name = "Deploy") =>
        TestApiKeys.Create(
            name,
            userId,
            keyHash: Guid.NewGuid().ToString("N"),
            createdAt: Now.AddDays(-1),
            expiresAt: expiresInSeconds is { } seconds ? Now.AddSeconds(seconds) : null,
            revokedAt: revoked ? Now.AddHours(-2) : null);

    private void AddUser(string userId) =>
        context.Users.Add(new ApplicationUser { Id = userId, UserName = userId, FullName = userId });

    private async Task<Dictionary<Guid, DateTime?>> SnapshotAsync()
    {
        context.ChangeTracker.Clear();
        return await context.ApiKeys.AsNoTracking().ToDictionaryAsync(key => key.Id, key => key.RevokedAt);
    }
}
