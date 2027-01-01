using IdentityHub.Domain.Constants;
using IdentityHub.Infrastructure;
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

namespace IdentityHub.Tests;

public sealed class SearchNameBackfillTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), $"identityhub-backfill-{Guid.NewGuid():N}");

    public SearchNameBackfillTests() => Directory.CreateDirectory(root);

    private ServiceProvider CreateProvider()
    {
        var settings = TestSecrets.Settings(root, TestSecrets.NewPassword());
        settings["Audit:IntegrityKey"] = TestSecrets.NewJwtKey();

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var environment = Mock.Of<IHostEnvironment>(
            item => item.EnvironmentName == "Development" && item.ContentRootPath == root);

        return new ServiceCollection()
            .AddLogging()
            .AddSingleton<IConfiguration>(configuration)
            .AddSingleton(environment)
            .AddInfrastructure(configuration, environment)
            .BuildServiceProvider();
    }

    [Fact]
    public async Task Backfill_FillsSearchNameForLegacyMalformedNames_WithoutBlockingStartup()
    {
        await using var provider = CreateProvider();
        await DatabaseInitializer.InitializeAsync(provider);

        string userId;

        using (var scope = provider.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = "legacy@identityhub.test", Email = "legacy@identityhub.test", FullName = "Legacy" };
            Assert.True((await users.CreateAsync(user, TestSecrets.NewPassword())).Succeeded);
            userId = user.Id;

            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users
                .Where(item => item.Id == userId)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(item => item.FullName, "a\uFFFEb")
                    .SetProperty(item => item.SearchName, string.Empty));
        }

        var capture = new CapturingLoggerProvider();

        using (var scope = provider.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var exception = await Record.ExceptionAsync(() =>
                SearchNameBackfill.RunAsync(context, capture.CreateLogger("backfill"), CancellationToken.None));

            Assert.Null(exception);
        }

        using (var scope = provider.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var stored = await context.Users.AsNoTracking().FirstAsync(item => item.Id == userId);

            Assert.Equal("ab", stored.SearchName);
        }

        var warning = Assert.Single(capture.Logs, log => log.Level == LogLevel.Warning);
        Assert.Contains("sanitized 1", warning.Message);
        Assert.DoesNotContain("a\uFFFEb", warning.Message);
        Assert.DoesNotContain("legacy@identityhub.test", warning.Message);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();

        try
        {
            Directory.Delete(root, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
