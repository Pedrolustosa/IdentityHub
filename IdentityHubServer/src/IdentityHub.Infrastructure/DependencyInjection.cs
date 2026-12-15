using IdentityHub.Application.Abstractions;
using IdentityHub.Infrastructure.Audit;
using IdentityHub.Infrastructure.Email;
using IdentityHub.Infrastructure.Identity;
using IdentityHub.Infrastructure.Oidc;
using IdentityHub.Infrastructure.Persistence;
using IdentityHub.Infrastructure.Services;
using IdentityHub.Infrastructure.Sessions;
using IdentityHub.Infrastructure.Settings;
using IdentityHub.Infrastructure.Storage;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Server;
using IdentityHub.Domain.Constants;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace IdentityHub.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<AppDbContext>(options =>
        {
            options.UseSqlite(configuration.GetConnectionString("Default"));
            options.UseOpenIddict();
        });

        services
            .AddIdentityCore<ApplicationUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = false;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddRoles<ApplicationRole>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders();

        services.Configure<DataProtectionTokenProviderOptions>(options => options.TokenLifespan = TimeSpan.FromHours(1));

        services.Configure<JwtSettings>(configuration.GetSection("Jwt"));
        services.Configure<SeedAdminSettings>(configuration.GetSection("SeedAdmin"));
        services.Configure<SessionValidationSettings>(configuration.GetSection("SessionValidation"));
        services.Configure<AuditSettings>(configuration.GetSection("Audit"));
        services.Configure<RegistrationSettings>(configuration.GetSection("Registration"));
        services.Configure<AppSettings>(configuration.GetSection("App"));
        services.Configure<EmailSettings>(configuration.GetSection("Email"));
        services.Configure<AiSettings>(configuration.GetSection("Ai"));
        services.Configure<TwoFactorSettings>(configuration.GetSection("TwoFactor"));
        services.Configure<StorageSettings>(configuration.GetSection("Storage"));
        services.Configure<OidcSettings>(configuration.GetSection("Oidc"));
        services.Configure<AccessRequestSettings>(configuration.GetSection("AccessRequests"));

        services.AddScoped<IIdentityService, IdentityService>();
        services.AddSingleton<IRegistrationPolicy, RegistrationPolicy>();
        services.AddScoped<ITokenService, TokenService>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddScoped<ITokenVersionService, TokenVersionService>();
        services.AddSingleton<SessionStateCache>();
        services.AddSingleton<ISessionInvalidator>(provider => provider.GetRequiredService<SessionStateCache>());
        services.AddScoped<ISessionStateReader, SessionStateReader>();
        services.AddScoped<ISessionValidator, SessionValidator>();
        services.AddSingleton<IUserAgentParser, UserAgentParser>();
        services.AddSingleton<AuditKeyProvider>();
        services.AddSingleton<AuditChainLock>();
        services.AddSingleton<AuditHealth>();
        services.AddSingleton<IAuditHealth>(provider => provider.GetRequiredService<AuditHealth>());
        services.AddSingleton<AuditFailureReporter>();
        services.AddScoped<AuditChain>();
        services.AddScoped<AuditLogWriter>();
        services.AddScoped<AuditChainBackfill>();
        services.AddScoped<IAuditedTransaction, AuditedTransaction>();
        services.AddScoped<IAuditIntegrityVerifier, AuditIntegrityVerifier>();
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<IAuditLogRepository, AuditLogRepository>();
        services.AddScoped<IApiKeyRepository, ApiKeyRepository>();
        services.AddScoped<IDashboardReader, DashboardReader>();
        services.AddScoped<IAccessSnapshotReader, AccessSnapshotReader>();
        services.AddScoped<IAccessRequestRepository, AccessRequestRepository>();
        services.AddMemoryCache();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IPermissionService, PermissionService>();
        services.AddHostedService<AccessExpirationService>();
        services.AddHostedService<AuditIntegrityHostedService>();
        services.AddSingleton<IApiKeyGenerator, ApiKeyGenerator>();
        services.AddSingleton<IFileStorage>(provider =>
        {
            var settings = provider.GetRequiredService<IOptions<StorageSettings>>().Value;
            var environment = provider.GetRequiredService<IHostEnvironment>();
            return new LocalFileStorage(Path.Combine(environment.ContentRootPath, settings.AvatarsPath));
        });

        services.AddOidcProvider(configuration);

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

    private static void AddOidcProvider(this IServiceCollection services, IConfiguration configuration)
    {
        var oidc = configuration.GetSection("Oidc").Get<OidcSettings>() ?? new OidcSettings();

        services.AddScoped<IOidcClientService, OidcClientService>();
        services.AddScoped<IOidcConsentService, OidcConsentService>();
        services.AddScoped<OidcPrincipalFactory>();

        services.AddOpenIddict()
            .AddCore(options => options.UseEntityFrameworkCore().UseDbContext<AppDbContext>())
            .AddServer(options =>
            {
                if (Uri.TryCreate(oidc.Issuer, UriKind.Absolute, out var issuer))
                {
                    options.SetIssuer(issuer);
                }

                options
                    .SetAuthorizationEndpointUris("connect/authorize")
                    .SetTokenEndpointUris("connect/token")
                    .SetUserInfoEndpointUris("connect/userinfo")
                    .SetEndSessionEndpointUris("connect/logout")
                    .SetIntrospectionEndpointUris("connect/introspect")
                    .SetRevocationEndpointUris("connect/revoke");

                options.AllowAuthorizationCodeFlow().AllowRefreshTokenFlow();
                options.RequireProofKeyForCodeExchange();
                options.RegisterScopes([.. OidcScopes.All]);

                options.SetAuthorizationCodeLifetime(TimeSpan.FromMinutes(oidc.AuthorizationCodeLifetimeMinutes));
                options.SetAccessTokenLifetime(TimeSpan.FromMinutes(oidc.AccessTokenLifetimeMinutes));
                options.SetIdentityTokenLifetime(TimeSpan.FromMinutes(oidc.IdTokenLifetimeMinutes));
                options.SetRefreshTokenLifetime(TimeSpan.FromDays(oidc.RefreshTokenLifetimeDays));
                options.DisableAccessTokenEncryption();

                options.Configure(server =>
                {
                    server.CodeChallengeMethods.Clear();
                    server.CodeChallengeMethods.Add(CodeChallengeMethods.Sha256);
                });

                options.UseAspNetCore()
                    .EnableAuthorizationEndpointPassthrough()
                    .EnableTokenEndpointPassthrough()
                    .EnableUserInfoEndpointPassthrough()
                    .EnableEndSessionEndpointPassthrough();
            })
            .AddValidation(options =>
            {
                options.UseLocalServer();
                options.UseAspNetCore();
                options.EnableAuthorizationEntryValidation();
                options.EnableTokenEntryValidation();
            });

        services.AddOptions<OpenIddictServerOptions>()
            .Configure<IHostEnvironment, IOptions<OidcSettings>>((options, environment, settings) =>
            {
                var signingKey = OidcKeyLoader.LoadOrCreate(
                    Path.Combine(environment.ContentRootPath, settings.Value.SigningKeyPath));
                var encryptionKey = OidcKeyLoader.LoadOrCreate(
                    Path.Combine(environment.ContentRootPath, settings.Value.EncryptionKeyPath));

                options.SigningCredentials.Add(new SigningCredentials(signingKey, SecurityAlgorithms.RsaSha256));
                options.EncryptionCredentials.Add(new EncryptingCredentials(
                    encryptionKey, SecurityAlgorithms.RsaOAEP, SecurityAlgorithms.Aes256CbcHmacSha512));
            });
    }
}
