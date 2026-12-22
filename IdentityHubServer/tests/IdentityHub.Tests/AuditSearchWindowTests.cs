using System.Text.Json;
using IdentityHub.Application.Features.Audit.Handler;
using IdentityHub.Application.Features.Audit.Query;
using IdentityHub.Domain.Entities;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IdentityHub.Tests;

public sealed class AuditSearchWindowTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);

    private readonly SqliteConnection connection = new("DataSource=:memory:");
    private readonly AppDbContext context;
    private readonly ListAuditLogsQueryHandler handler;

    public AuditSearchWindowTests()
    {
        connection.Open();
        context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        context.Database.EnsureCreated();
        handler = new ListAuditLogsQueryHandler(new AuditLogRepository(context), new FakeTimeProvider(Now));

        Add(context, "recent@example.test", Now.AddDays(-2));
        Add(context, "edge@example.test", Now.AddDays(-30));
        Add(context, "old@example.test", Now.AddDays(-31));
        Add(context, "ancient@example.test", Now.AddDays(-200));
        context.SaveChanges();
    }

    public void Dispose()
    {
        context.Dispose();
        connection.Dispose();
    }

    private static void Add(AppDbContext db, string actorEmail, DateTime occurredAt)
    {
        db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            Action = AuditAction.LoginSuccess,
            ActorEmail = actorEmail,
            Succeeded = true,
            OccurredAt = occurredAt
        });
    }

    private async Task<IReadOnlyList<string?>> SearchAsync(string? search, DateTime? from = null, DateTime? to = null)
    {
        var result = await handler.HandleAsync(
            new ListAuditLogsQuery(search, null, null, from, to, 1, 20, 30), CancellationToken.None);

        return result.Value!.Items.Select(item => item.ActorEmail).ToList();
    }

    [Fact]
    public async Task TextWithoutFrom_SearchesOnlyTheDefaultWindow()
    {
        Assert.Equal(["recent@example.test", "edge@example.test"], await SearchAsync("example.test"));
    }

    [Fact]
    public async Task TextWithExplicitFrom_KeepsTheGivenStart()
    {
        Assert.Equal(
            ["recent@example.test", "edge@example.test", "old@example.test", "ancient@example.test"],
            await SearchAsync("example.test", from: Now.AddYears(-1)));
    }

    [Fact]
    public async Task TextWithOnlyTo_CountsTheWindowBackFromTo()
    {
        Assert.Equal(
            ["edge@example.test", "old@example.test"],
            await SearchAsync("example.test", to: Now.AddDays(-20)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task NoText_IsNotLimited(string? search)
    {
        Assert.Equal(4, (await SearchAsync(search)).Count);
    }

    [Fact]
    public async Task Endpoint_UsesTheConfiguredWindow()
    {
        using var factory = new ApiTestFactory(overrides: new()
        {
            ["SeedAdmin:RequirePasswordChange"] = "false",
            ["Audit:SearchDefaultWindowDays"] = "5"
        });
        using var client = factory.CreateHttpsClient();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Add(db, "window-new@example.test", DateTime.UtcNow.AddDays(-1));
            Add(db, "window-old@example.test", DateTime.UtcNow.AddDays(-10));
            await db.SaveChangesAsync();
        }

        var token = (await ApiTestFactory.ReadAsync(
                await ApiTestFactory.LoginAsync(client, TestSecrets.AdminEmail, factory.AdminPassword)))
            .GetProperty("auth").GetProperty("accessToken").GetString();

        async Task<IReadOnlyList<string?>> EmailsAsync(string url)
        {
            using var response = await ApiTestFactory.SendAsync(client, HttpMethod.Get, url, null, token);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return body.RootElement.GetProperty("items").EnumerateArray()
                .Select(item => item.GetProperty("actorEmail").GetString()).ToList();
        }

        Assert.Equal(["window-new@example.test"], await EmailsAsync("/api/audit-logs?search=window-"));
        Assert.Equal(
            ["window-new@example.test", "window-old@example.test"],
            await EmailsAsync($"/api/audit-logs?search=window-&from={DateTime.UtcNow.AddDays(-30):yyyy-MM-ddTHH:mm:ssZ}"));
    }
}
