using System.Text.Json;
using System.Text.Json.Serialization;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Dashboard.Handler;
using IdentityHub.Application.Features.Dashboard.Query;
using IdentityHub.Application.Requests;
using IdentityHub.Domain.Enums;
using Microsoft.Extensions.Caching.Memory;
using Moq;

namespace IdentityHub.Tests;

public sealed class GetDashboardQueryHandlerTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 11, 15, 30, 0, DateTimeKind.Utc);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly Mock<IDashboardReader> reader = new();
    private readonly MemoryCache cache = new(new MemoryCacheOptions());

    public GetDashboardQueryHandlerTests()
    {
        reader.Setup(item => item.CountUsersAsync(It.IsAny<CancellationToken>())).ReturnsAsync(4);
        reader.Setup(item => item.CountInactiveUsersAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        reader.Setup(item => item.CountUsersByRoleAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new RoleCountDto("User", 3)]);
        reader.Setup(item => item.CountTwoFactorEnabledAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        reader.Setup(item => item.CountActiveSessionsAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync(2);
        reader.Setup(item => item.CountActiveApiKeysAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync(3);
        reader.Setup(item => item.GetDailyActivityAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new DailyActivityDto(new DateOnly(2026, 12, 11), 5, 2, 1),
                new DailyActivityDto(new DateOnly(2026, 12, 7), 1, 0, 2)
            ]);
        reader.Setup(item => item.GetTopFailedLoginsAsync(
                It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new FailedLoginDto("maria@identityhub.dev", 3), new FailedLoginDto(string.Empty, 2)]);
        reader.Setup(item => item.GetRecentActivityAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new RecentActivityDto(Now.AddMinutes(-5), AuditAction.LoginSuccess, "admin@identityhub.dev", true)]);
    }

    public void Dispose() => cache.Dispose();

    private GetDashboardQueryHandler CreateHandler() => new(reader.Object, cache, new FixedTimeProvider(Now));

    [Theory]
    [InlineData(5)]
    [InlineData(365)]
    [InlineData(0)]
    public async Task Handle_RejectsUnsupportedPeriod(int days)
    {
        var result = await CreateHandler().HandleAsync(new GetDashboardQuery(days), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorKind.Validation, result.Kind);
        Assert.False(RequestValidation.IsValid(new DashboardRequest(days)));
    }

    [Theory]
    [InlineData(7)]
    [InlineData(30)]
    [InlineData(90)]
    public async Task Handle_AcceptsSupportedPeriods(int days)
    {
        var result = await CreateHandler().HandleAsync(new GetDashboardQuery(days), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(days, result.Value!.Days);
        Assert.True(RequestValidation.IsValid(new DashboardRequest(days)));
    }

    [Fact]
    public void Request_DefaultsToSevenDays()
    {
        Assert.Equal(7, new DashboardRequest().Days);
    }

    [Theory]
    [InlineData(7)]
    [InlineData(30)]
    [InlineData(90)]
    public async Task Handle_DailySeries_HasOneEntryPerDayInAscendingOrderWithZeros(int days)
    {
        var result = await CreateHandler().HandleAsync(new GetDashboardQuery(days), CancellationToken.None);

        var series = result.Value!.DailyActivity!;
        Assert.Equal(days, series.Count);
        Assert.Equal(new DateOnly(2026, 12, 11).AddDays(-(days - 1)), series[0].Date);
        Assert.Equal(new DateOnly(2026, 12, 11), series[^1].Date);
        Assert.Equal(series.OrderBy(item => item.Date).Select(item => item.Date), series.Select(item => item.Date));
        Assert.Equal(series.Count, series.Select(item => item.Date).Distinct().Count());

        var empty = series.Single(item => item.Date == new DateOnly(2026, 12, 10));
        Assert.Equal((0, 0, 0), (empty.LoginSuccess, empty.LoginFailed, empty.Registrations));

        var today = series[^1];
        Assert.Equal((5, 2, 1), (today.LoginSuccess, today.LoginFailed, today.Registrations));
        Assert.Equal(3, result.Value.Summary.NewUsersInPeriod);
    }

    [Fact]
    public async Task Handle_QueriesReaderWithPeriodStartingAtMidnightUtc()
    {
        await CreateHandler().HandleAsync(new GetDashboardQuery(7), CancellationToken.None);

        reader.Verify(item => item.GetDailyActivityAsync(
            new DateTime(2026, 12, 5, 0, 0, 0, DateTimeKind.Utc), Now, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData("maria@identityhub.dev", "ma***@identityhub.dev")]
    [InlineData("jo@example.com", "jo***@example.com")]
    [InlineData("a@example.com", "a***@example.com")]
    [InlineData("", "unknown")]
    [InlineData("   ", "unknown")]
    [InlineData(null, "unknown")]
    public void MaskEmail_HidesLocalPartAndKeepsDomain(string? email, string expected)
    {
        Assert.Equal(expected, GetDashboardQueryHandler.MaskEmail(email));
    }

    [Fact]
    public async Task Handle_MasksFailedLogins_AndGroupsEmptyEmailsAsUnknown()
    {
        reader.Setup(item => item.GetTopFailedLoginsAsync(
                It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new FailedLoginDto("maria@identityhub.dev", 3),
                new FailedLoginDto(string.Empty, 2),
                new FailedLoginDto("  ", 2),
                new FailedLoginDto("a@b.com", 1)
            ]);

        var result = await CreateHandler().HandleAsync(new GetDashboardQuery(7), CancellationToken.None);

        Assert.Equal(
            [new FailedLoginDto("unknown", 4), new FailedLoginDto("ma***@identityhub.dev", 3), new FailedLoginDto("a***@b.com", 1)],
            result.Value!.TopFailedLogins);
    }

    [Fact]
    public async Task Handle_UsersByRole_AlwaysContainsAdminAndUser()
    {
        var result = await CreateHandler().HandleAsync(new GetDashboardQuery(7), CancellationToken.None);

        Assert.Equal([new RoleCountDto("Admin", 0), new RoleCountDto("User", 3)], result.Value!.UsersByRole);
    }

    [Fact]
    public async Task Handle_ComputesSummary()
    {
        var result = await CreateHandler().HandleAsync(new GetDashboardQuery(7), CancellationToken.None);

        var summary = result.Value!.Summary;
        Assert.Equal(4, summary.TotalUsers);
        Assert.Equal(3, summary.ActiveUsers);
        Assert.Equal(1, summary.InactiveUsers);
        Assert.Equal(25.0m, summary.TwoFactorEnabledPercent);
        Assert.Equal(2, summary.ActiveSessions);
        Assert.Equal(3, summary.ActiveApiKeys);
    }

    [Fact]
    public async Task Handle_TwoFactorPercent_IsZeroWithoutUsers()
    {
        reader.Setup(item => item.CountUsersAsync(It.IsAny<CancellationToken>())).ReturnsAsync(0);
        reader.Setup(item => item.CountInactiveUsersAsync(It.IsAny<CancellationToken>())).ReturnsAsync(0);
        reader.Setup(item => item.CountTwoFactorEnabledAsync(It.IsAny<CancellationToken>())).ReturnsAsync(0);

        var result = await CreateHandler().HandleAsync(new GetDashboardQuery(7), CancellationToken.None);

        Assert.Equal(0m, result.Value!.Summary.TwoFactorEnabledPercent);
    }

    [Fact]
    public async Task Handle_OmitsBlocksOfMissingModules()
    {
        reader.Setup(item => item.CountInactiveUsersAsync(It.IsAny<CancellationToken>())).ReturnsAsync((int?)null);
        reader.Setup(item => item.CountTwoFactorEnabledAsync(It.IsAny<CancellationToken>())).ReturnsAsync((int?)null);
        reader.Setup(item => item.CountActiveSessionsAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync((int?)null);
        reader.Setup(item => item.CountActiveApiKeysAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync((int?)null);
        reader.Setup(item => item.GetDailyActivityAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<DailyActivityDto>?)null);
        reader.Setup(item => item.GetTopFailedLoginsAsync(
                It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<FailedLoginDto>?)null);
        reader.Setup(item => item.GetRecentActivityAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<RecentActivityDto>?)null);

        var result = await CreateHandler().HandleAsync(new GetDashboardQuery(7), CancellationToken.None);

        using var document = JsonDocument.Parse(JsonSerializer.Serialize(result.Value, Json));
        var root = document.RootElement;
        var summary = root.GetProperty("summary");

        Assert.True(summary.TryGetProperty("totalUsers", out _));
        Assert.True(root.TryGetProperty("usersByRole", out _));

        foreach (var name in new[] { "activeUsers", "inactiveUsers", "newUsersInPeriod", "twoFactorEnabledPercent", "activeSessions", "activeApiKeys" })
        {
            Assert.False(summary.TryGetProperty(name, out _), name);
        }

        foreach (var name in new[] { "dailyActivity", "topFailedLogins", "recentActivity" })
        {
            Assert.False(root.TryGetProperty(name, out _), name);
        }
    }

    [Fact]
    public async Task Handle_CachesResultPerPeriod()
    {
        var handler = CreateHandler();

        var first = await handler.HandleAsync(new GetDashboardQuery(7), CancellationToken.None);
        var second = await handler.HandleAsync(new GetDashboardQuery(7), CancellationToken.None);

        Assert.Same(first.Value, second.Value);
        reader.Verify(item => item.CountUsersAsync(It.IsAny<CancellationToken>()), Times.Once);

        var other = await handler.HandleAsync(new GetDashboardQuery(30), CancellationToken.None);

        Assert.Equal(30, other.Value!.Days);
        Assert.Equal(30, other.Value.DailyActivity!.Count);
        Assert.Equal(7, second.Value!.DailyActivity!.Count);
        reader.Verify(item => item.CountUsersAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task Handle_ResponseContainsNoSensitiveFields()
    {
        var result = await CreateHandler().HandleAsync(new GetDashboardQuery(7), CancellationToken.None);

        var json = JsonSerializer.Serialize(result.Value, Json);

        foreach (var name in new[] { "userAgent", "ipAddress", "token", "hash", "password", "details", "key\"", "prefix" })
        {
            Assert.DoesNotContain(name, json, StringComparison.OrdinalIgnoreCase);
        }

        Assert.DoesNotContain("maria@identityhub.dev", json, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class FixedTimeProvider(DateTime now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(now);
    }
}
