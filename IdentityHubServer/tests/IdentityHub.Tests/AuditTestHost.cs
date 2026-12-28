using IdentityHub.Application;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Entities;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure;
using IdentityHub.Infrastructure.Audit;
using IdentityHub.Infrastructure.Identity;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Moq;
using System.Diagnostics.Metrics;

namespace IdentityHub.Tests;

internal sealed class AuditTestHost : IDisposable
{
    public const string SealExistingOnStartup = "Audit:Chain:SealExistingOnStartup";
    public const string BlockInserts =
        "CREATE TRIGGER TR_Test_BlockAudit BEFORE INSERT ON AuditLogs BEGIN SELECT RAISE(ABORT, 'disk failure'); END;";
    private readonly string root = Path.Combine(Path.GetTempPath(), $"identityhub-audit-{Guid.NewGuid():N}");

    public AuditTestHost(Dictionary<string, string?>? overrides = null)
    {
        Directory.CreateDirectory(root);
        var settings = TestSecrets.Settings(root, TestSecrets.NewPassword());

        foreach (var (key, value) in overrides ?? [])
        {
            settings[key] = value;
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();

        Services = new ServiceCollection()
            .AddLogging(builder => builder.AddProvider(Logs))
            .AddSingleton<IConfiguration>(configuration)
            .AddSingleton(Mock.Of<IHostEnvironment>(
                item => item.EnvironmentName == "Development" && item.ContentRootPath == root))
            .AddApplication()
            .AddInfrastructure(configuration, Mock.Of<IHostEnvironment>(
                item => item.EnvironmentName == "Development" && item.ContentRootPath == root))
            .BuildServiceProvider();

        Telemetry = new MetricCollector(Services.GetRequiredService<IMeterFactory>());

        using var scope = Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.Migrate();
    }

    public CapturingLoggerProvider Logs { get; } = new();

    public MetricCollector Telemetry { get; }

    public ServiceProvider Services { get; }

    public AuditHealth Health => Services.GetRequiredService<AuditHealth>();

    public static AuditEntry Entry(AuditAction action = AuditAction.RoleAssigned, string? details = "User", string? target = null) =>
        new(action, null, "actor@example.test", target, null, "203.0.113.10", "agent", details, true);

    public async Task<T> ScopedAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        using var scope = Services.CreateScope();

        return await action(scope.ServiceProvider);
    }

    public Task<T> QueryAsync<T>(Func<AppDbContext, Task<T>> query) =>
        ScopedAsync(services => query(services.GetRequiredService<AppDbContext>()));

    public Task<int> SqlAsync(string sql) => QueryAsync(context => context.Database.ExecuteSqlRawAsync(sql));

    public async Task TamperAsync(string sql)
    {
        await SqlAsync("DROP TRIGGER IF EXISTS TR_AuditLogs_BlockUpdate; DROP TRIGGER IF EXISTS TR_AuditLogs_BlockDelete;");
        await SqlAsync(sql);
    }

    public async Task RecordAsync(int count, AuditAction action = AuditAction.LoginSuccess)
    {
        for (var index = 0; index < count; index++)
        {
            await ScopedAsync(async services =>
            {
                await services.GetRequiredService<IAuditService>()
                    .RecordAsync(Entry(action, $"event {index}"), CancellationToken.None);

                return true;
            });
        }
    }

    public Task<List<AuditLog>> LogsAsync() =>
        QueryAsync(context => context.AuditLogs.AsNoTracking().OrderBy(log => log.Sequence).ToListAsync());

    public Task<AuditVerificationResponse> VerifyAsync() =>
        ScopedAsync(services => services.GetRequiredService<IAuditIntegrityVerifier>().VerifyAsync(CancellationToken.None));

    public Task StartApiAsync() => DatabaseInitializer.InitializeAsync(Services);

    public Task<int> BackfillAsync() =>
        ScopedAsync(services => services.GetRequiredService<AuditChainBackfill>().RunAsync(CancellationToken.None));

    public Task<Result> CreateRoleAsync(string name, AuditEntry? entry = null) => ScopedAsync(services =>
        services.GetRequiredService<IAuditedTransaction>().ExecuteAsync(
            async _ =>
            {
                var created = await services.GetRequiredService<RoleManager<ApplicationRole>>().CreateAsync(new ApplicationRole(name));

                return created.Succeeded
                    ? Result.Success()
                    : Result.Failure(ErrorKind.Conflict, "The role already exists.", ErrorCodes.RoleNameInUse);
            },
            () => entry ?? Entry(AuditAction.RoleCreated, name),
            CancellationToken.None));

    public Task<bool> RoleExistsAsync(string name) =>
        QueryAsync(context => context.Roles.AnyAsync(role => role.Name == name));

    public void Dispose()
    {
        Telemetry.Dispose();
        Services.Dispose();
        SqliteConnection.ClearAllPools();

        try
        {
            Directory.Delete(root, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
