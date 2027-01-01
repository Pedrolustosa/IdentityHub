using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Audit;
using IdentityHub.Infrastructure.Identity;
using IdentityHub.Infrastructure.Settings;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;

namespace IdentityHub.Infrastructure.Persistence;

public static class DatabaseInitializer
{
    private const string SystemActor = "system";

    public static async Task InitializeAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var provider = scope.ServiceProvider;
        var context = provider.GetRequiredService<AppDbContext>();
        provider.GetRequiredService<IFileStorage>();

        if (context.Database.GetMigrations().Any())
        {
            await context.Database.MigrateAsync();
        }
        else
        {
            await context.Database.EnsureCreatedAsync();
        }

        await SearchNameBackfill.RunAsync(
            context,
            provider.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(SearchNameBackfill).FullName!),
            CancellationToken.None);
        await provider.GetRequiredService<TotpKeyProtection>().RunAsync(CancellationToken.None);
        await provider.GetRequiredService<AuditChainBackfill>().RunAsync(CancellationToken.None);
        await SeedScopesAsync(provider);
        await SeedRolesAsync(provider);
        await SeedAdminAsync(provider, context);
    }

    public static async Task<bool> HasAdminAsync(AppDbContext context)
    {
        return (await context.Database.GetAppliedMigrationsAsync()).Any() && await AnyAdminAsync(context);
    }

    private static Task<bool> AnyAdminAsync(AppDbContext context) =>
        context.UserRoles.AnyAsync(userRole =>
            context.Roles.Any(role => role.Id == userRole.RoleId && role.Name == Roles.Admin));

    private static async Task SeedScopesAsync(IServiceProvider provider)
    {
        var scopeManager = provider.GetRequiredService<IOpenIddictScopeManager>();

        foreach (var oidcScope in OidcScopeCatalog.All)
        {
            if (await scopeManager.FindByNameAsync(oidcScope.Name) is null)
            {
                await scopeManager.CreateAsync(new OpenIddictScopeDescriptor
                {
                    Name = oidcScope.Name,
                    DisplayName = oidcScope.DisplayName,
                    Description = oidcScope.Description
                });
            }
        }
    }

    private static async Task SeedRolesAsync(IServiceProvider provider)
    {
        var roleManager = provider.GetRequiredService<RoleManager<ApplicationRole>>();

        foreach (var name in Roles.All)
        {
            var role = await roleManager.FindByNameAsync(name);

            if (role is null)
            {
                EnsureSucceeded(
                    await roleManager.CreateAsync(new ApplicationRole(name) { IsSystem = true }),
                    $"create the {name} role");
            }
            else if (!role.IsSystem)
            {
                role.IsSystem = true;
                EnsureSucceeded(await roleManager.UpdateAsync(role), $"update the {name} role");
            }
        }
    }

    private static async Task SeedAdminAsync(IServiceProvider provider, AppDbContext context)
    {
        if (await AnyAdminAsync(context))
        {
            return;
        }

        var settings = provider.GetRequiredService<IOptions<SeedAdminSettings>>().Value;

        if (string.IsNullOrWhiteSpace(settings.Email) || string.IsNullOrWhiteSpace(settings.Password))
        {
            throw new InvalidOperationException(
                "SeedAdmin:Email and SeedAdmin:Password are required while the database has no Admin user.");
        }

        var result = await provider.GetRequiredService<IAuditedTransaction>().ExecuteAsync(
            _ => CreateAdminAsync(provider, settings),
            created => new AuditEntry(
                created.Action, null, SystemActor, created.User.Id, created.User.Email, null, null, Roles.Admin, true),
            CancellationToken.None);

        if (!result.IsSuccess)
        {
            throw new InvalidOperationException($"Database seed failed: could not create the Admin user. {result.Error}");
        }
    }

    private static async Task<Result<(ApplicationUser User, AuditAction Action)>> CreateAdminAsync(
        IServiceProvider provider, SeedAdminSettings settings)
    {
        var userManager = provider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = await userManager.FindByEmailAsync(settings.Email);
        var action = AuditAction.RoleAssigned;

        if (admin is null)
        {
            var isDevelopment = provider.GetRequiredService<IHostEnvironment>().IsDevelopment();

            admin = new ApplicationUser
            {
                UserName = settings.Email,
                Email = settings.Email,
                FullName = settings.FullName,
                MustChangePassword = settings.RequirePasswordChange || !isDevelopment
            };

            EnsureSucceeded(await userManager.CreateAsync(admin, settings.Password), "create the Admin user", settings);
            action = AuditAction.AdminBootstrapCreated;
        }

        EnsureSucceeded(await userManager.AddToRoleAsync(admin, Roles.Admin), "assign the Admin role", settings);

        if (!await userManager.IsInRoleAsync(admin, Roles.Admin))
        {
            throw new InvalidOperationException("Database seed failed: the Admin role was not assigned.");
        }

        return Result<(ApplicationUser, AuditAction)>.Success((admin, action));
    }

    private static void EnsureSucceeded(IdentityResult result, string operation, SeedAdminSettings? settings = null)
    {
        if (result.Succeeded)
        {
            return;
        }

        var errors = string.Join("; ", result.Errors.Select(error => $"{error.Code}: {Redact(error.Description, settings)}"));

        throw new InvalidOperationException($"Database seed failed: could not {operation}. {errors}");
    }

    private static string Redact(string description, SeedAdminSettings? settings)
    {
        return settings is null
            ? description
            : description
                .Replace(settings.Password, "***", StringComparison.Ordinal)
                .Replace(settings.Email, EmailMask.Mask(settings.Email), StringComparison.OrdinalIgnoreCase);
    }
}
