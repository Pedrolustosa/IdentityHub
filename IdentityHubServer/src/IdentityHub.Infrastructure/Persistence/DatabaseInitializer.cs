using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Domain.Constants;
using IdentityHub.Infrastructure.Identity;
using IdentityHub.Infrastructure.Settings;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;

namespace IdentityHub.Infrastructure.Persistence;

public static class DatabaseInitializer
{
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

        var roleManager = provider.GetRequiredService<RoleManager<ApplicationRole>>();

        foreach (var name in Roles.All)
        {
            var role = await roleManager.FindByNameAsync(name);

            if (role is null)
            {
                await roleManager.CreateAsync(new ApplicationRole(name) { IsSystem = true });
            }
            else if (!role.IsSystem)
            {
                role.IsSystem = true;
                await roleManager.UpdateAsync(role);
            }
        }

        await SeedAdminAsync(provider);
    }

    private static async Task SeedAdminAsync(IServiceProvider provider)
    {
        var settings = provider.GetRequiredService<IOptions<SeedAdminSettings>>().Value;

        if (string.IsNullOrWhiteSpace(settings.Email) || string.IsNullOrWhiteSpace(settings.Password))
        {
            return;
        }

        var userManager = provider.GetRequiredService<UserManager<ApplicationUser>>();

        if (await userManager.FindByEmailAsync(settings.Email) is not null)
        {
            return;
        }

        var admin = new ApplicationUser
        {
            UserName = settings.Email,
            Email = settings.Email,
            FullName = settings.FullName
        };

        var created = await userManager.CreateAsync(admin, settings.Password);

        if (!created.Succeeded)
        {
            throw new InvalidOperationException(
                "Failed to seed admin user: " + string.Join(" ", created.Errors.Select(error => error.Description)));
        }

        await userManager.AddToRoleAsync(admin, Roles.Admin);
    }
}
