using System.Net;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Backup;
using IdentityHub.Infrastructure.Persistence;
using IdentityHub.Infrastructure.Settings;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using IdentityHub.Infrastructure.Telemetry;
using IdentityHub.Infrastructure.Email;
using Microsoft.Extensions.Logging.Abstractions;
using IdentityHub.Application.Telemetry;

namespace IdentityHub.Tests;

public sealed class BackupTests : IDisposable
{
    private readonly MetricCollector telemetry = new();
    private readonly TemporaryFolder folder = new();
    private readonly ManualTimeProvider time = new(new DateTime(2026, 3, 1, 10, 0, 0));
    private readonly AuditTestHost host = new();

    private string BackupFolder => folder.Combine("backups");

    [Fact]
    public async Task SuccessfulRun_IsCountedOnceAndFeedsTheAgeGauge()
    {
        using var spans = new ActivityCollector();
        var state = new BackupState();
        var service = CreateService(state);
        _ = new IdentityHubGauges(
            telemetry.Factory,
            new EmailQueue(NullLogger<EmailQueue>.Instance, telemetry.Metrics),
            state,
            Settings("backups"),
            time);

        Assert.True((await service.RunAsync(CancellationToken.None)).IsSuccess);
        time.Advance(TimeSpan.FromMinutes(90));
        telemetry.ObserveGauges();

        Assert.Equal("success", telemetry.Single(MetricNames.BackupRuns).Tag(MetricNames.ResultTag));
        Assert.Equal(5400, telemetry.Single(MetricNames.BackupLastSuccessAge).Value);
        Assert.Equal(
            IdentityHubTelemetry.ResultOk,
            spans.Single(SpanNames.BackupRun).GetTagItem(IdentityHubTelemetry.ResultTag));
    }

    [Fact]
    public async Task SkippedRuns_AreNotCounted()
    {
        var disabled = new SqliteBackupService(
            host.Services.GetRequiredService<IConfiguration>(),
            Mock.Of<IHostEnvironment>(item => item.ContentRootPath == folder.Root),
            Options.Create(new BackupSettings { Enabled = false, Path = "backups" }),
            new BackupState(),
            time,
            telemetry.Metrics,
            host.Services.GetRequiredService<ILogger<SqliteBackupService>>());

        Assert.False((await disabled.RunAsync(CancellationToken.None)).IsSuccess);
        Assert.Empty(telemetry.Of(MetricNames.BackupRuns));
    }

    public void Dispose()
    {
        host.Dispose();
        folder.Dispose();
        telemetry.Dispose();
    }

    private static IOptions<BackupSettings> Settings(string path, int retain = 7) =>
        Options.Create(new BackupSettings { Enabled = true, Path = path, Retain = retain });

    private SqliteBackupService CreateService(BackupState state, string path = "backups", int retain = 7) => new(
        host.Services.GetRequiredService<IConfiguration>(),
        Mock.Of<IHostEnvironment>(item => item.ContentRootPath == folder.Root),
        Settings(path, retain),
        state,
        time,
        telemetry.Metrics,
        host.Services.GetRequiredService<ILogger<SqliteBackupService>>());

    private static async Task<(string Integrity, List<string> Users, List<string> Roles)> ReadAsync(string connection)
    {
        await using var context = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).UseOpenIddict().Options);

        return (
            (await context.Database.SqlQueryRaw<string>("PRAGMA integrity_check").ToListAsync()).Single(),
            await context.Users.OrderBy(user => user.Id).Select(user => $"{user.Id} {user.Email}").ToListAsync(),
            await context.Roles.OrderBy(role => role.Id).Select(role => $"{role.Id} {role.Name}").ToListAsync());
    }

    private static async Task<string> LoginAsync(HttpClient client, string email, string password) =>
        (await ApiTestFactory.ReadAsync(await ApiTestFactory.LoginAsync(client, email, password)))
        .GetProperty("auth").GetProperty("accessToken").GetString()!;

    [Fact]
    public async Task Backup_RestoredInANewDatabase_HasTheSameUsersAndRoles()
    {
        await host.CreateRoleAsync(Roles.User);
        await host.CreateRoleAsync("Support");

        foreach (var name in new[] { "first", "second" })
        {
            var created = await host.ScopedAsync(services => services.GetRequiredService<IIdentityService>()
                .CreateUserAsync(name, $"{name}@example.test", null, TestSecrets.NewPassword(), Roles.User));
            Assert.True(created.IsSuccess);
        }

        var state = new BackupState();
        var backup = await CreateService(state).RunAsync(CancellationToken.None);

        Assert.True(backup.IsSuccess);
        Assert.Equal("identityhub-20260301100000.db", backup.Value!.FileName);
        var path = Path.Combine(BackupFolder, backup.Value.FileName);
        Assert.Equal([path], Directory.GetFiles(BackupFolder));
        Assert.Equal(new FileInfo(path).Length, backup.Value.SizeBytes);
        Assert.Equal(time.UtcNow, state.LastSuccessAtUtc);
        Assert.Contains(host.Logs.Logs, log => log.Message.StartsWith("BACKUP_COMPLETED file=identityhub-20260301100000.db"));

        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
        }

        var restored = folder.Combine("restored.db");
        File.Copy(path, restored);
        var source = await ReadAsync(
            host.Services.GetRequiredService<IConfiguration>().GetConnectionString("Default")!);
        var copy = await ReadAsync($"Data Source={restored}");

        Assert.Equal("ok", copy.Integrity);
        Assert.Equal(2, copy.Users.Count);
        Assert.Equal(source.Users, copy.Users);
        Assert.Equal(source.Roles, copy.Roles);
    }

    [Fact]
    public async Task Backup_WhileAnotherConnectionIsWriting_Succeeds()
    {
        await using var writer = new SqliteConnection(
            host.Services.GetRequiredService<IConfiguration>().GetConnectionString("Default"));
        await writer.OpenAsync();
        await using var begin = writer.CreateCommand();
        begin.CommandText = "BEGIN EXCLUSIVE";
        await begin.ExecuteNonQueryAsync();

        var backup = await CreateService(new BackupState()).RunAsync(CancellationToken.None);

        Assert.True(backup.IsSuccess);
    }

    [Fact]
    public async Task Retention_KeepsTheNewestAndIgnoresOtherFiles()
    {
        Directory.CreateDirectory(BackupFolder);
        await File.WriteAllTextAsync(Path.Combine(BackupFolder, "identityhub-manual.db"), "kept");
        await File.WriteAllTextAsync(Path.Combine(BackupFolder, "identityhub-20260101000000.db.tmp"), "left behind");
        var service = CreateService(new BackupState(), retain: 2);

        for (var index = 0; index < 4; index++)
        {
            Assert.True((await service.RunAsync(CancellationToken.None)).IsSuccess);
            time.Advance(TimeSpan.FromHours(1));
        }

        Assert.Equal(
            ["identityhub-20260301120000.db", "identityhub-20260301130000.db", "identityhub-manual.db"],
            Directory.GetFiles(BackupFolder).Select(Path.GetFileName).Order());
        Assert.Equal(new DateTime(2026, 3, 1, 13, 0, 0, DateTimeKind.Utc), service.FindLastBackup());
    }

    [Fact]
    public async Task WriteFailure_IsLoggedWithoutStoppingTheService()
    {
        await File.WriteAllTextAsync(folder.Combine("blocked"), string.Empty);
        var state = new BackupState();
        using var service = new BackupHostedService(
            CreateService(state, "blocked"), state, Settings("blocked"), TimeProvider.System,
            host.Services.GetRequiredService<ILogger<BackupHostedService>>());

        await service.StartAsync(CancellationToken.None);

        for (var attempt = 0; attempt < 200 && host.Logs.Logs.All(log => !log.Message.StartsWith("BACKUP_FAILED")); attempt++)
        {
            await Task.Delay(20);
        }

        await Task.Delay(50);
        Assert.False(service.ExecuteTask!.IsCompleted);
        Assert.Null(state.LastSuccessAtUtc);
        Assert.NotNull(state.LastFailureAtUtc);
        var failure = Assert.Single(host.Logs.Logs, log => log.Message.StartsWith("BACKUP_FAILED"));
        Assert.Equal(LogLevel.Error, failure.Level);
        Assert.DoesNotContain(folder.Root, failure.Message);
        Assert.Null(failure.Exception);
        Assert.Equal("failure", telemetry.Single(MetricNames.BackupRuns).Tag(MetricNames.ResultTag));

        await service.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Endpoint_CreatesABackupOnlyForAdminsWithinTheLimit()
    {
        using var factory = new ApiTestFactory(overrides: new()
        {
            ["SeedAdmin:RequirePasswordChange"] = "false",
            ["Backup:Enabled"] = "true",
            ["Backup:Path"] = BackupFolder
        });
        using var client = factory.CreateHttpsClient();
        var password = TestSecrets.NewPassword();

        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IIdentityService>()
                .CreateUserAsync("Member", "member@example.test", null, password, Roles.User);
        }

        var state = factory.Services.GetRequiredService<BackupState>();

        for (var attempt = 0; attempt < 200 && state.LastSuccessAtUtc is null; attempt++)
        {
            await Task.Delay(50);
        }

        await Task.Delay(200);
        var member = await LoginAsync(client, "member@example.test", password);
        var admin = await LoginAsync(client, TestSecrets.AdminEmail, factory.AdminPassword);

        Task<HttpResponseMessage> Send(string? token) =>
            ApiTestFactory.SendAsync(client, HttpMethod.Post, "/api/admin/backups", token: token);

        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(member)).StatusCode);

        using var response = await Send(admin);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await ApiTestFactory.ReadAsync(response);
        Assert.Equal(["fileName", "sizeBytes"], body.EnumerateObject().Select(item => item.Name));
        var fileName = body.GetProperty("fileName").GetString()!;
        Assert.True(File.Exists(Path.Combine(BackupFolder, fileName)));
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Send(admin)).StatusCode);

        using var check = factory.Services.CreateScope();
        var log = await check.ServiceProvider.GetRequiredService<AppDbContext>().AuditLogs
            .SingleAsync(item => item.Action == AuditAction.BackupStarted);
        Assert.Equal((true, fileName), (log.Succeeded, log.Details));
    }

    [Fact]
    public async Task Endpoint_WhenBackupsAreDisabled_ReturnsConflict()
    {
        using var factory = new ApiTestFactory(overrides: new() { ["SeedAdmin:RequirePasswordChange"] = "false" });
        using var client = factory.CreateHttpsClient();
        var admin = await LoginAsync(client, TestSecrets.AdminEmail, factory.AdminPassword);

        using var response = await ApiTestFactory.SendAsync(client, HttpMethod.Post, "/api/admin/backups", token: admin);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(
            ErrorCodes.BackupDisabled, (await ApiTestFactory.ReadAsync(response)).GetProperty("code").GetString());
    }
}
