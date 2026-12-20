using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IdentityHub.Tests;

public sealed class OidcTestFactory : WebApplicationFactory<Program>
{
    public const string ClientId = "test-app";
    public const string RedirectUri = "http://localhost:5173/cb";
    public const string LoginUiUrl = "http://localhost:4200";

    private readonly string root = Path.Combine(Path.GetTempPath(), $"identityhub-oidc-{Guid.NewGuid():N}");

    public OidcTestFactory(string? keyDirectory = null)
    {
        Directory.CreateDirectory(root);
        KeyDirectory = keyDirectory ?? Path.Combine(root, "keys");
    }

    public string KeyDirectory { get; }

    public string AdminPassword { get; } = TestSecrets.NewPassword();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        foreach (var (key, value) in TestSecrets.Settings(root, AdminPassword))
        {
            builder.UseSetting(key, value);
        }

        builder.UseSetting("Oidc:SigningKeyPath", Path.Combine(KeyDirectory, "signing.pem"));
        builder.UseSetting("Oidc:EncryptionKeyPath", Path.Combine(KeyDirectory, "encryption.pem"));
        builder.UseSetting("Oidc:LoginUiUrl", LoginUiUrl);
        builder.UseSetting("Email:Provider", "Log");
    }

    public HttpClient CreateBrowser() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false,
        HandleCookies = true
    });

    public async Task CreatePublicClientAsync()
    {
        using var scope = Services.CreateScope();
        var clients = scope.ServiceProvider.GetRequiredService<IOidcClientService>();

        await clients.CreateAsync(
            new OidcClientData(
                ClientId,
                "Test App",
                OidcClientType.Public,
                OidcConsentType.Explicit,
                [RedirectUri],
                [],
                ["openid", "profile", "email", "roles", "offline_access"]),
            null,
            CancellationToken.None);
    }

    public async Task<string> CreateUserAsync(string email, string password)
    {
        using var scope = Services.CreateScope();
        var identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();
        var result = await identity.CreateUserAsync("Oidc Tester", email, null, password, "User");
        return result.Value!.Id;
    }

    public async Task SetActiveAsync(string userId, bool isActive)
    {
        using var scope = Services.CreateScope();
        var identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();
        await identity.SetActiveAsync(userId, isActive);
    }

    public async Task ConfirmEmailAsync(string userId)
    {
        using var scope = Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await context.Users.Where(user => user.Id == userId)
            .ExecuteUpdateAsync(update => update.SetProperty(user => user.EmailConfirmed, true));
    }

    public async Task RequirePasswordChangeAsync(string userId)
    {
        using var scope = Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await context.Users.Where(user => user.Id == userId)
            .ExecuteUpdateAsync(update => update.SetProperty(user => user.MustChangePassword, true));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (disposing)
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
}
