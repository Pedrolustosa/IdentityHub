using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Features.ApiKey;
using IdentityHub.Infrastructure.Telemetry;
using Moq;

namespace IdentityHub.Tests;

public sealed class ApiKeyRevokerTests : IDisposable
{
    private readonly MetricCollector telemetry = new();
    private readonly Mock<IApiKeyRepository> apiKeys = new();
    private readonly ManualTimeProvider time = new(new DateTime(2026, 3, 1, 10, 0, 0, DateTimeKind.Utc));

    public void Dispose() => telemetry.Dispose();

    private ApiKeyRevoker CreateRevoker() => new(apiKeys.Object, telemetry.Metrics, time);

    [Fact]
    public async Task RevokeForUser_ReturnsTheCountAndRecordsTheMetricOnlyWhenCompleted()
    {
        apiKeys.Setup(repository => repository.RevokeAllByUserAsync("user-1", time.UtcNow, It.IsAny<CancellationToken>()))
            .ReturnsAsync(2);
        var revoker = CreateRevoker();

        var revocation = await revoker.RevokeForUserAsync(
            "user-1", ApiKeyRevocationReason.PasswordChanged, CancellationToken.None);

        Assert.Equal(new ApiKeyRevocation("user-1", ApiKeyRevocationReason.PasswordChanged, 2), revocation);
        Assert.Empty(telemetry.Of(MetricNames.ApiKeysRevoked));

        revoker.Completed(revocation);

        var measurement = telemetry.Single(MetricNames.ApiKeysRevoked);
        Assert.Equal(2, measurement.Value);
        Assert.Equal("password_changed", measurement.Tag(MetricNames.ReasonTag));
    }

    [Fact]
    public async Task RevokeAll_WithoutActiveKeys_RecordsNothing()
    {
        apiKeys.Setup(repository => repository.RevokeAllAsync(time.UtcNow, It.IsAny<CancellationToken>())).ReturnsAsync(0);
        var revoker = CreateRevoker();

        var revocation = await revoker.RevokeAllAsync(ApiKeyRevocationReason.AllSessionsRevoked, CancellationToken.None);
        revoker.Completed(revocation);

        Assert.Empty(revocation.ToAuditEntries("admin-1", null, null));
        Assert.Empty(telemetry.Of(MetricNames.ApiKeysRevoked));
    }

    [Theory]
    [InlineData(ApiKeyRevocationReason.PasswordChanged, "password_changed")]
    [InlineData(ApiKeyRevocationReason.PasswordReset, "password_reset")]
    [InlineData(ApiKeyRevocationReason.SessionsRevokedByAdmin, "sessions_revoked_by_admin")]
    [InlineData(ApiKeyRevocationReason.AllSessionsRevoked, "all_sessions_revoked")]
    [InlineData(ApiKeyRevocationReason.UserDeactivated, "user_deactivated")]
    public void AuditEntry_CarriesOnlyTheReasonAndTheCount(ApiKeyRevocationReason reason, string label)
    {
        var entry = Assert.Single(new ApiKeyRevocation("user-1", reason, 3).ToAuditEntries("admin-1", "10.0.0.1", "agent"));

        Assert.Equal(Domain.Enums.AuditAction.ApiKeysRevoked, entry.Action);
        Assert.Equal("admin-1", entry.ActorUserId);
        Assert.Equal("user-1", entry.TargetUserId);
        Assert.Equal($"reason {label}; count 3", entry.Details);
        Assert.True(entry.Succeeded);
    }
}
