using System.Text.Json;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.ApiKey.Commands;
using IdentityHub.Application.Features.ApiKey.Handler;
using IdentityHub.Application.Features.ApiKey.Query;
using IdentityHub.Application.Requests;
using IdentityHub.Domain.Entities;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Services;
using Moq;

namespace IdentityHub.Tests;

public class ApiKeyCommandHandlerTests
{
    private readonly Mock<IApiKeyRepository> apiKeys = new();
    private readonly Mock<IAuditService> audit = new();
    private readonly ApiKeyGenerator generator = new();
    private readonly List<AuditEntry> entries = [];

    public ApiKeyCommandHandlerTests()
    {
        audit.Setup(service => service.RecordAsync(It.IsAny<AuditEntry>(), It.IsAny<CancellationToken>()))
            .Callback((AuditEntry entry, CancellationToken _) => entries.Add(entry))
            .Returns(Task.CompletedTask);
    }

    private CreateApiKeyCommandHandler CreateHandler() => new(apiKeys.Object, generator, new FakeAuditedTransaction(audit.Object));

    private static CreateApiKeyCommand Create(string name = "CI pipeline", int? days = 90) =>
        new("user-1", name, ApiKeyScope.ReadOnly, days, "agent", "127.0.0.1");

    [Fact]
    public async Task Create_ReturnsFullKeyAndStoresOnlyTheHash()
    {
        ApiKey? stored = null;
        apiKeys.Setup(repository => repository.AddAsync(It.IsAny<ApiKey>(), It.IsAny<CancellationToken>()))
            .Callback((ApiKey key, CancellationToken _) => stored = key)
            .Returns(Task.CompletedTask);

        var result = await CreateHandler().HandleAsync(Create(), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var key = result.Value!.Key;
        Assert.StartsWith("ihk_", key);
        Assert.NotNull(stored);
        Assert.Equal(generator.ComputeHash(key), stored!.KeyHash);
        Assert.Equal(key[..8], stored.Prefix);
        Assert.Equal(ApiKeyScope.ReadOnly, stored.Scope);
        Assert.NotNull(stored.ExpiresAt);
        Assert.DoesNotContain(key, JsonSerializer.Serialize(stored));
        Assert.DoesNotContain(key, JsonSerializer.Serialize(result.Value.ApiKey));
        Assert.Equal(ApiKeyStatus.Active, result.Value.ApiKey.Status);

        var entry = Assert.Single(entries);
        Assert.Equal(AuditAction.ApiKeyCreated, entry.Action);
        Assert.Equal($"{stored.Prefix} CI pipeline", entry.Details);
        Assert.DoesNotContain(key, JsonSerializer.Serialize(entry));
        Assert.DoesNotContain(stored.KeyHash, JsonSerializer.Serialize(entry));
    }

    [Fact]
    public async Task Create_WithoutExpiration_CreatesNonExpiringKey()
    {
        ApiKey? stored = null;
        apiKeys.Setup(repository => repository.AddAsync(It.IsAny<ApiKey>(), It.IsAny<CancellationToken>()))
            .Callback((ApiKey key, CancellationToken _) => stored = key)
            .Returns(Task.CompletedTask);

        var result = await CreateHandler().HandleAsync(Create(days: null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Null(stored!.ExpiresAt);
    }

    [Fact]
    public async Task Create_WhenLimitReached_ReturnsConflict()
    {
        apiKeys.Setup(repository => repository.CountActiveAsync("user-1", It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(10);

        var result = await CreateHandler().HandleAsync(Create(), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorKind.Conflict, result.Kind);
        Assert.Equal(ErrorCodes.ApiKeyLimitReached, result.Code);
        apiKeys.Verify(repository => repository.AddAsync(It.IsAny<ApiKey>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Create_WithNameInUse_ReturnsConflict()
    {
        apiKeys.Setup(repository => repository.ActiveNameExistsAsync("user-1", "CI pipeline", It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var result = await CreateHandler().HandleAsync(Create("  CI pipeline "), CancellationToken.None);

        Assert.Equal(ErrorKind.Conflict, result.Kind);
        Assert.Equal(ErrorCodes.ApiKeyNameInUse, result.Code);
        apiKeys.Verify(repository => repository.AddAsync(It.IsAny<ApiKey>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(366)]
    public async Task Create_WithExpirationOutOfRange_IsRejected(int days)
    {
        Assert.False(RequestValidation.IsValid(new CreateApiKeyRequest("CI pipeline", ApiKeyScope.ReadOnly, days)));

        var result = await CreateHandler().HandleAsync(Create(days: days), CancellationToken.None);

        Assert.Equal(ErrorKind.Validation, result.Kind);
        apiKeys.Verify(repository => repository.AddAsync(It.IsAny<ApiKey>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("")]
    public void Request_WithInvalidName_IsRejected(string name)
    {
        Assert.False(RequestValidation.IsValid(new CreateApiKeyRequest(name)));
        Assert.False(RequestValidation.IsValid(new CreateApiKeyRequest(new string('a', 81))));
        Assert.True(RequestValidation.IsValid(new CreateApiKeyRequest("Deploy", ApiKeyScope.FullAccess, 365)));
        Assert.True(RequestValidation.IsValid(new CreateApiKeyRequest("Deploy")));
    }

    [Fact]
    public async Task List_ComputesStatusAndNeverExposesHash()
    {
        var now = DateTime.UtcNow;
        var keys = new List<ApiKey>
        {
            new() { Id = Guid.NewGuid(), UserId = "user-1", Name = "active", Prefix = "ihk_aaaa", KeyHash = "hash-active", CreatedAt = now.AddMinutes(-1), ExpiresAt = now.AddDays(1) },
            new() { Id = Guid.NewGuid(), UserId = "user-1", Name = "expired", Prefix = "ihk_bbbb", KeyHash = "hash-expired", CreatedAt = now.AddDays(-3), ExpiresAt = now.AddDays(-1) },
            new() { Id = Guid.NewGuid(), UserId = "user-1", Name = "revoked", Prefix = "ihk_cccc", KeyHash = "hash-revoked", CreatedAt = now.AddDays(-2), ExpiresAt = now.AddDays(-1), RevokedAt = now.AddDays(-2) }
        };
        apiKeys.Setup(repository => repository.ListByUserAsync("user-1", It.IsAny<CancellationToken>())).ReturnsAsync(keys);

        var result = await new ListApiKeysQueryHandler(apiKeys.Object).HandleAsync(new ListApiKeysQuery("user-1"), CancellationToken.None);

        var items = result.Value!;
        Assert.Equal(["active", "revoked", "expired"], items.Select(item => item.Name));
        Assert.Equal([ApiKeyStatus.Active, ApiKeyStatus.Revoked, ApiKeyStatus.Expired], items.Select(item => item.Status));

        var json = JsonSerializer.Serialize(items);
        Assert.DoesNotContain("hash-", json);
        Assert.DoesNotContain("KeyHash", json);
        Assert.DoesNotContain("\"Key\"", json);
    }

    [Fact]
    public async Task Revoke_KeyOfAnotherUserOrMissing_ReturnsNotFound()
    {
        apiKeys.Setup(repository => repository.GetForUserAsync(It.IsAny<Guid>(), "user-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync((ApiKey?)null);

        var result = await new RevokeApiKeyCommandHandler(apiKeys.Object, new FakeAuditedTransaction(audit.Object))
            .HandleAsync(new RevokeApiKeyCommand("user-1", Guid.NewGuid(), null, null), CancellationToken.None);

        Assert.Equal(ErrorKind.NotFound, result.Kind);
        apiKeys.Verify(repository => repository.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Revoke_Twice_IsIdempotent()
    {
        var apiKey = new ApiKey { Id = Guid.NewGuid(), UserId = "user-1", Name = "CI", Prefix = "ihk_abcd", KeyHash = "secret-hash", CreatedAt = DateTime.UtcNow };
        apiKeys.Setup(repository => repository.GetForUserAsync(apiKey.Id, "user-1", It.IsAny<CancellationToken>())).ReturnsAsync(apiKey);
        var handler = new RevokeApiKeyCommandHandler(apiKeys.Object, new FakeAuditedTransaction(audit.Object));
        var command = new RevokeApiKeyCommand("user-1", apiKey.Id, null, null);

        var first = await handler.HandleAsync(command, CancellationToken.None);
        var revokedAt = apiKey.RevokedAt;
        var second = await handler.HandleAsync(command, CancellationToken.None);

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.NotNull(revokedAt);
        Assert.Equal(revokedAt, apiKey.RevokedAt);
        apiKeys.Verify(repository => repository.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        var entry = Assert.Single(entries);
        Assert.Equal(AuditAction.ApiKeyRevoked, entry.Action);
        Assert.Equal("ihk_abcd CI", entry.Details);
    }
}
