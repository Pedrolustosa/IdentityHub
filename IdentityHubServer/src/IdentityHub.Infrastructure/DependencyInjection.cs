using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Options;
using IdentityHub.Application.Telemetry;
using IdentityHub.Infrastructure.Audit;
using IdentityHub.Infrastructure.Backup;
using IdentityHub.Infrastructure.Cleanup;
using IdentityHub.Infrastructure.Email;
using IdentityHub.Infrastructure.Health;
using IdentityHub.Infrastructure.Identity;
using IdentityHub.Infrastructure.Oidc;
using IdentityHub.Infrastructure.Persistence;
using IdentityHub.Infrastructure.Security;
using IdentityHub.Infrastructure.Services;
using IdentityHub.Infrastructure.Sessions;
using IdentityHub.Infrastructure.Settings;
using IdentityHub.Infrastructure.Storage;
using IdentityHub.Infrastructure.Telemetry;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Server;
using OpenIddict.Validation;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace IdentityHub.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddPersistedDataProtection(configuration, environment);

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
            })
            .AddRoles<ApplicationRole>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders();

        services.AddSingleton<TotpKeyCipher>();
        services.Replace(ServiceDescriptor.Scoped<IUserStore<ApplicationUser>, ProtectedUserStore>());
        services.AddScoped<TotpKeyProtection>();

        services.Configure<DataProtectionTokenProviderOptions>(options => options.TokenLifespan = TimeSpan.FromHours(1));

        services.Configure<JwtSettings>(configuration.GetSection("Jwt"));
        services.Configure<AuthOptions>(configuration.GetSection(AuthOptions.SectionName));
        services.Configure<LoginThrottleOptions>(configuration.GetSection(LoginThrottleOptions.SectionName));
        services.Configure<CleanupSettings>(configuration.GetSection("Cleanup"));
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

        services.AddSingleton<PasswordDecoy>();
        services.AddSingleton<LoginThrottleKey>();
        services.AddSingleton<LoginThrottleMaintenance>();
        services.TryAddScoped<IClientOrigin, UnknownClientOrigin>();
        services.AddScoped<ILoginThrottle, LoginThrottleService>();
        services.AddScoped<IdentityService>();
        services.AddScoped<IAccountService>(provider => provider.GetRequiredService<IdentityService>());
        services.AddScoped<IRoleService>(provider => provider.GetRequiredService<IdentityService>());
        services.AddScoped<IProfileService>(provider => provider.GetRequiredService<IdentityService>());
        services.AddScoped<ICredentialService>(provider => provider.GetRequiredService<IdentityService>());
        services.AddScoped<ITwoFactorService>(provider => provider.GetRequiredService<IdentityService>());
        services.AddScoped<IUserProvisioningService>(provider => provider.GetRequiredService<IdentityService>());
        services.AddSingleton<IRegistrationPolicy, RegistrationPolicy>();
        services.AddScoped<ITokenService, TokenService>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddScoped<ITokenVersionService, TokenVersionService>();
        services.AddSingleton<SessionStateCache>();
        services.AddSingleton<ISessionInvalidator>(provider => provider.GetRequiredService<SessionStateCache>());
        services.AddScoped<ISessionStateReader, SessionStateReader>();
        services.AddScoped<IUserSecurityStateReader, UserSecurityStateReader>();
        services.AddScoped<ISessionValidator, SessionValidator>();
        services.AddScoped<IOidcCookieValidator, OidcCookieValidator>();
        services.AddScoped<IOidcSessionRevoker, OpenIddictSessionRevoker>();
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
        services.TryAddSingleton<TimeProvider>(TimeProvider.System);
        services.AddIdentityHubMetrics();
        services.AddScoped<IPermissionService, PermissionService>();
        services.AddHostedService<AccessExpirationService>();
        services.AddHostedService<AuditIntegrityHostedService>();
        services.AddSingleton<TokenCleanupState>();
        services.AddHostedService<TokenCleanupHostedService>();
        services.AddSingleton<IApiKeyGenerator, ApiKeyGenerator>();
        services.AddSingleton<IFileStorage>(provider =>
        {
            var settings = provider.GetRequiredService<IOptions<StorageSettings>>().Value;
            var environment = provider.GetRequiredService<IHostEnvironment>();
            return new LocalFileStorage(Path.Combine(environment.ContentRootPath, settings.AvatarsPath));
        });

        services.AddOidcProvider(configuration);
        services.AddOperations(configuration);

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

        services.TryAddSingleton<EmailDeliveryPolicy>();
        services.AddSingleton<EmailQueue>();
        services.AddSingleton<IEmailDispatcher>(provider => provider.GetRequiredService<EmailQueue>());
        services.AddHostedService<EmailDispatchService>();

        return services;
    }

    public static IServiceCollection AddIdentityHubMetrics(this IServiceCollection services)
    {
        services.AddMetrics();
        services.TryAddSingleton<IdentityHubMetrics>();
        services.TryAddSingleton<IAuthMetrics>(provider => provider.GetRequiredService<IdentityHubMetrics>());
        services.TryAddSingleton<ISecurityMetrics>(provider => provider.GetRequiredService<IdentityHubMetrics>());
        services.TryAddSingleton<IOperationsMetrics>(provider => provider.GetRequiredService<IdentityHubMetrics>());
        services.TryAddSingleton<IdentityHubGauges>();

        return services;
    }

    private static void AddOperations(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<BackupSettings>(configuration.GetSection("Backup"));
        services.AddSingleton<BackupState>();
        services.AddSingleton<SqliteBackupService>();
        services.AddSingleton<IBackupService>(provider => provider.GetRequiredService<SqliteBackupService>());
        services.AddHostedService<BackupHostedService>();

        services.AddSingleton<IReadinessReporter, ReadinessReporter>();
        services.AddHealthChecks()
            .AddCheck<DatabaseHealthCheck>("database", HealthStatus.Unhealthy)
            .AddCheck<MigrationsHealthCheck>("migrations", HealthStatus.Unhealthy)
            .AddCheck<KeysHealthCheck>("keys", HealthStatus.Unhealthy)
            .AddCheck<StorageHealthCheck>("storage", HealthStatus.Unhealthy)
            .AddCheck<EmailHealthCheck>("email", HealthStatus.Degraded)
            .AddCheck<BackupHealthCheck>("backup", HealthStatus.Degraded)
            .AddCheck<AuditHealthCheck>("audit", HealthStatus.Degraded)
            .AddCheck<TokenCleanupHealthCheck>("token-cleanup", HealthStatus.Degraded);
    }

    private static void AddOidcProvider(this IServiceCollection services, IConfiguration configuration)
    {
        var oidc = configuration.GetSection("Oidc").Get<OidcSettings>() ?? new OidcSettings();

        services.AddScoped<IOidcClientService, OidcClientService>();
        services.AddScoped<IOidcConsentService, OidcConsentService>();
        services.AddScoped<IOidcTokenPruner, OpenIddictTokenPruner>();
        services.AddScoped<OidcPrincipalFactory>();
        services.AddSingleton<OidcKeyChangeNotifier>();
        services.AddSingleton<IOptionsChangeTokenSource<OpenIddictServerOptions>>(
            provider => provider.GetRequiredService<OidcKeyChangeNotifier>());
        services.AddSingleton<IOptionsChangeTokenSource<OpenIddictValidationOptions>>(
            provider => provider.GetRequiredService<OidcKeyChangeNotifier>());
        services.AddSingleton<OidcKeyStore>();
        services.AddSingleton<IOidcKeyManager>(provider => provider.GetRequiredService<OidcKeyStore>());
        services.AddHostedService<OidcKeyMaintenanceService>();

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
            .Configure<OidcKeyStore>(SetCredentials)
            .PostConfigure<OidcKeyStore>(SetCredentials);
    }

    private static void SetCredentials(OpenIddictServerOptions options, OidcKeyStore keys)
    {
        options.SigningCredentials.Clear();
        options.SigningCredentials.AddRange(keys.Select(OidcKeyType.Signing)
            .Select(item => new SigningCredentials(item.Key, SecurityAlgorithms.RsaSha256)));
        options.EncryptionCredentials.Clear();
        options.EncryptionCredentials.AddRange(keys.Select(OidcKeyType.Encryption)
            .Select(item => new EncryptingCredentials(
                item.Key, SecurityAlgorithms.RsaOAEP, SecurityAlgorithms.Aes256CbcHmacSha512)));
    }
}
