using IdentityHub.Application.Abstractions;
using IdentityHub.Infrastructure.Email;
using IdentityHub.Infrastructure.Identity;
using IdentityHub.Infrastructure.Persistence;
using IdentityHub.Infrastructure.Services;
using IdentityHub.Infrastructure.Settings;
using IdentityHub.Infrastructure.Storage;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace IdentityHub.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<AppDbContext>(options =>
            options.UseSqlite(configuration.GetConnectionString("Default")));

        services
            .AddIdentityCore<ApplicationUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = false;
            })
            .AddRoles<ApplicationRole>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders();

        services.Configure<DataProtectionTokenProviderOptions>(options => options.TokenLifespan = TimeSpan.FromHours(1));

        services.Configure<JwtSettings>(configuration.GetSection("Jwt"));
        services.Configure<SeedAdminSettings>(configuration.GetSection("SeedAdmin"));
        services.Configure<AppSettings>(configuration.GetSection("App"));
        services.Configure<EmailSettings>(configuration.GetSection("Email"));
        services.Configure<AiSettings>(configuration.GetSection("Ai"));
        services.Configure<TwoFactorSettings>(configuration.GetSection("TwoFactor"));
        services.Configure<StorageSettings>(configuration.GetSection("Storage"));

        services.AddScoped<IIdentityService, IdentityService>();
        services.AddScoped<ITokenService, TokenService>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddSingleton<IUserAgentParser, UserAgentParser>();
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<IAuditLogRepository, AuditLogRepository>();
        services.AddScoped<IApiKeyRepository, ApiKeyRepository>();
        services.AddScoped<IDashboardReader, DashboardReader>();
        services.AddMemoryCache();
        services.AddScoped<IPermissionService, PermissionService>();
        services.AddSingleton<IApiKeyGenerator, ApiKeyGenerator>();
        services.AddSingleton<IFileStorage>(provider =>
        {
            var settings = provider.GetRequiredService<IOptions<StorageSettings>>().Value;
            var environment = provider.GetRequiredService<IHostEnvironment>();
            return new LocalFileStorage(Path.Combine(environment.ContentRootPath, settings.AvatarsPath));
        });

        services.AddHttpClient<IAiClient, AnthropicAiClient>(client =>
        {
            client.BaseAddress = new Uri("https://api.anthropic.com/");
            client.Timeout = TimeSpan.FromSeconds(Math.Max(configuration.GetValue("Ai:TimeoutSeconds", 30), 1));
        });

        if (string.Equals(configuration["Email:Provider"], "Smtp", StringComparison.OrdinalIgnoreCase))
        {
            services.AddScoped<IEmailService, SmtpEmailService>();
        }
        else
        {
            services.AddScoped<IEmailService, LogEmailService>();
        }

        return services;
    }
}
