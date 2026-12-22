using System.Globalization;
using System.Net;
using System.Threading.RateLimiting;
using IdentityHub.Api.Authentication;
using IdentityHub.Api.Authorization;
using IdentityHub.Api.Observability;
using IdentityHub.Api.Security;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Infrastructure.Services;
using Microsoft.AspNetCore.Authentication;
using IdentityHub.Infrastructure.Settings;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using IdentityHub.Api.OpenApi;
using Microsoft.OpenApi;

namespace IdentityHub.Api.Extensions;

public static class ServiceCollectionExtensions
{
    public const string PasswordResetPolicy = "password-reset";
    public const string AssistantPolicy = "assistant";
    public const string AvatarPolicy = "avatar";
    public const string TwoFactorPolicy = "two-factor";
    public const string AccessRequestsPolicy = "access-requests";
    public const string RegisterPolicy = "register";
    public const string LoginPolicy = "login";
    public const string RefreshTokenPolicy = "refresh-token";
    public const string ChangePasswordPolicy = "change-password";
    public const string AuditVerifyPolicy = "audit-verify";
    public const string OidcKeyRotationPolicy = "oidc-key-rotation";
    public const string BackupPolicy = "backup";
    public const string RevokeAllSessionsPolicy = "revoke-all-sessions";
    public const string ConfirmEmailPolicy = "confirm-email";
    public const string ResendConfirmationPolicy = "resend-confirmation";
    public const int ApiKeyRequestsPerMinute = 60;
    public const int UserRequestsPerMinute = 10;
    public const int AuditVerificationsPerMinute = 2;

    public static readonly TimeSpan CorsPreflightMaxAge = TimeSpan.FromMinutes(10);

    public static IServiceCollection AddJwtAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        var jwt = configuration.GetSection("Jwt").Get<JwtSettings>() ?? new JwtSettings();

        services
            .AddAuthentication(ApiKeyAuthenticationDefaults.JwtOrApiKeyScheme)
            .AddPolicyScheme(ApiKeyAuthenticationDefaults.JwtOrApiKeyScheme, ApiKeyAuthenticationDefaults.JwtOrApiKeyScheme, options =>
            {
                options.ForwardDefaultSelector = context =>
                    context.Request.Headers.ContainsKey(ApiKeyAuthenticationDefaults.HeaderName)
                        ? ApiKeyAuthenticationDefaults.Scheme
                        : JwtBearerDefaults.AuthenticationScheme;
            })
            .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(ApiKeyAuthenticationDefaults.Scheme, null)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = JwtTokenRules.CreateValidationParameters(jwt);
                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = SessionTokenEvents.ValidateAsync,
                    OnChallenge = SessionTokenEvents.ChallengeAsync
                };
            })
            .AddCookie(OidcSessionDefaults.Scheme);

        services.AddOptions<CookieAuthenticationOptions>(OidcSessionDefaults.Scheme)
            .Configure<IOptions<OidcSettings>>((options, settings) =>
            {
                options.Cookie.Name = OidcSessionDefaults.Scheme;
                options.Cookie.HttpOnly = true;
                options.Cookie.Path = "/";
                options.Cookie.SameSite = Enum.TryParse<SameSiteMode>(settings.Value.IdpCookieSameSite, true, out var sameSite)
                    ? sameSite
                    : SameSiteMode.Lax;
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.ExpireTimeSpan = TimeSpan.FromHours(settings.Value.IdpSessionHours);
                options.SlidingExpiration = false;
                options.Events.OnValidatePrincipal = OidcSessionEvents.ValidatePrincipal;
                options.Events.OnRedirectToLogin = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return Task.CompletedTask;
                };
                options.Events.OnRedirectToAccessDenied = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return Task.CompletedTask;
                };
            });

        services.AddSingleton<TokenRejectionThrottle>();
        services.AddAuthorization();
        services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
        services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();

        return services;
    }

    public static IServiceCollection AddSwagger(this IServiceCollection services)
    {
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = "IdentityHub API",
                Version = "v1",
                Description = "User management platform with authentication, profiles and roles."
            });

            options.AddSecurityDefinition(ApiKeyAuthenticationDefaults.JwtOnly, new OpenApiSecurityScheme
            {
                Name = "Authorization",
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                In = ParameterLocation.Header,
                Description = "Paste the access token."
            });

            options.AddSecurityDefinition(ApiKeyAuthenticationDefaults.Scheme, new OpenApiSecurityScheme
            {
                Name = ApiKeyAuthenticationDefaults.HeaderName,
                Type = SecuritySchemeType.ApiKey,
                In = ParameterLocation.Header,
                Description = "Paste a personal API key (ihk_...)."
            });

            options.AddSecurityDefinition(RefreshCookieOptions.SchemeName, new OpenApiSecurityScheme
            {
                Name = RefreshCookieOptions.SecureName,
                Type = SecuritySchemeType.ApiKey,
                In = ParameterLocation.Cookie,
                Description = "HttpOnly refresh token cookie set at sign-in; the browser sends it, scripts cannot read it."
            });

            options.CustomOperationIds(api => OpenApiTags.OperationId(
                api.ActionDescriptor.RouteValues["controller"], api.ActionDescriptor.RouteValues["action"]));
            options.TagActionsBy(api => [OpenApiTags.For(api.ActionDescriptor.RouteValues["controller"])]);
            options.OrderActionsBy(api => $"{api.RelativePath}:{api.HttpMethod}");
            options.OperationFilter<SecurityRequirementsOperationFilter>();
            options.OperationFilter<StandardResponsesOperationFilter>();
            options.OperationFilter<RefreshCookieOperationFilter>();
            options.SchemaFilter<ProblemDetailsSchemaFilter>();
        });

        return services;
    }

    public static IServiceCollection AddCorsPolicy(this IServiceCollection services, IConfiguration configuration)
    {
        var origins = configuration.GetSection("Cors:Origins").Get<string[]>() ?? [];

        services.AddCors(options =>
            options.AddDefaultPolicy(policy =>
                policy.WithOrigins(origins)
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .AllowCredentials()
                    .SetPreflightMaxAge(CorsPreflightMaxAge)
                    .WithExposedHeaders(
                        Microsoft.Net.Http.Headers.HeaderNames.RetryAfter, CorrelationIdMiddleware.HeaderName)));

        return services;
    }

    public static IServiceCollection AddRefreshCookie(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<RefreshCookieOptions>(configuration.GetSection(RefreshCookieOptions.SectionName));
        services.AddSingleton<IRefreshCookie, RefreshCookie>();

        return services;
    }

    public static IServiceCollection AddClientOrigin(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.Replace(ServiceDescriptor.Scoped<IClientOrigin, HttpClientOrigin>());

        return services;
    }

    public static bool TrustsForwardedHeaders(IConfiguration configuration, IHostEnvironment environment)
    {
        return environment.IsDevelopment()
            || ReadAddresses(configuration, "KnownProxies").Length > 0
            || ReadAddresses(configuration, "KnownNetworks").Length > 0;
    }

    public static IServiceCollection AddForwardedHeadersSupport(
        this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 1;

            if (!environment.IsDevelopment())
            {
                options.KnownProxies.Clear();
                options.KnownIPNetworks.Clear();
            }

            foreach (var proxy in ReadAddresses(configuration, "KnownProxies"))
            {
                options.KnownProxies.Add(IPAddress.Parse(proxy));
            }

            foreach (var network in ReadAddresses(configuration, "KnownNetworks"))
            {
                options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
            }
        });

        return services;
    }

    public static IServiceCollection AddRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<RateLimitingSettings>(configuration.GetSection("RateLimiting"));
        services.AddRateLimiter(_ => { });
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<RateLimitingSettings>>((options, limits) =>
        {
            var settings = limits.Value;

            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = WriteRejectionAsync;

            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            {
                var apiKeyId = context.User.FindFirst(ApiKeyAuthenticationDefaults.ApiKeyIdClaim)?.Value;

                return apiKeyId is null
                    ? CreatePartition(settings, $"ip:{ClientKey(context, settings)}", settings.GlobalAnonymous)
                    : CreatePartition(settings, $"key:{apiKeyId}", PerMinute(ApiKeyRequestsPerMinute));
            });

            options.AddPolicy(RegisterPolicy, context =>
                CreatePartition(settings, $"{context.Request.Method}:{ClientKey(context, settings)}", settings.Register));
            options.AddPolicy(LoginPolicy, context =>
                CreatePartition(settings, ClientKey(context, settings), settings.Login));
            options.AddPolicy(RefreshTokenPolicy, context =>
                CreatePartition(settings, ClientKey(context, settings), settings.RefreshToken));
            options.AddPolicy(ChangePasswordPolicy, context =>
                CreatePartition(settings, UserKey(context, settings), settings.ChangePassword));
            options.AddPolicy(PasswordResetPolicy, context =>
                CreatePartition(settings, ClientKey(context, settings), settings.PasswordReset));
            options.AddPolicy(TwoFactorPolicy, context =>
                CreatePartition(settings, ClientKey(context, settings), settings.TwoFactor));
            options.AddPolicy(ConfirmEmailPolicy, context =>
                CreatePartition(settings, ClientKey(context, settings), settings.ConfirmEmail));
            options.AddPolicy(ResendConfirmationPolicy, context =>
                CreatePartition(settings, ClientKey(context, settings), settings.ResendConfirmation));

            options.AddPolicy(AuditVerifyPolicy, context =>
                CreatePartition(settings, UserKey(context, settings), PerMinute(AuditVerificationsPerMinute)));

            options.AddPolicy(OidcKeyRotationPolicy, context =>
                CreatePartition(settings, UserKey(context, settings), PerMinute(1)));
            options.AddPolicy(BackupPolicy, context =>
                CreatePartition(settings, UserKey(context, settings), new RateLimitRule(1, 300)));
            options.AddPolicy(RevokeAllSessionsPolicy, context =>
                CreatePartition(settings, UserKey(context, settings), new RateLimitRule(1, 600)));

            foreach (var policy in new[] { AssistantPolicy, AvatarPolicy, AccessRequestsPolicy })
            {
                options.AddPolicy(policy, context =>
                    CreatePartition(settings, UserKey(context, settings), PerMinute(UserRequestsPerMinute)));
            }
        });

        return services;
    }

    public static RateLimiterOptions CreateTokenEndpointRateLimiterOptions(RateLimitingSettings settings)
    {
        return new RateLimiterOptions
        {
            RejectionStatusCode = StatusCodes.Status429TooManyRequests,
            GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                CreatePartition(settings, ClientKey(context, settings), settings.ConnectToken)),
            OnRejected = WriteRejectionAsync
        };
    }

    private static string[] ReadAddresses(IConfiguration configuration, string name) =>
        (configuration.GetSection($"ForwardedHeaders:{name}").Get<string[]>() ?? [])
        .Where(value => !string.IsNullOrWhiteSpace(value))
        .ToArray();

    private static string ClientKey(HttpContext context, RateLimitingSettings settings) =>
        ClientPartitionKey.From(context.Connection.RemoteIpAddress, settings.Ipv6PrefixLength);

    private static string UserKey(HttpContext context, RateLimitingSettings settings) =>
        context.User.FindFirst("sub")?.Value ?? ClientKey(context, settings);

    private static RateLimitRule PerMinute(int permitLimit) => new(permitLimit, 60);

    private static RateLimitPartition<string> CreatePartition(RateLimitingSettings settings, string key, RateLimitRule rule)
    {
        return settings.Enabled
            ? RateLimitPartition.GetFixedWindowLimiter(
                key,
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = rule.PermitLimit,
                    Window = TimeSpan.FromSeconds(rule.WindowSeconds),
                    QueueLimit = 0
                })
            : RateLimitPartition.GetNoLimiter(key);
    }

    private static async ValueTask WriteRejectionAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        var response = context.HttpContext.Response;
        response.StatusCode = StatusCodes.Status429TooManyRequests;

        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            var seconds = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds));
            response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
        }

        var problemDetails = context.HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>();

        await problemDetails.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = context.HttpContext,
            ProblemDetails =
            {
                Status = StatusCodes.Status429TooManyRequests,
                Title = "Too many requests",
                Detail = "Too many requests. Please try again later.",
                Extensions = { ["code"] = ErrorCodes.RateLimited }
            }
        });
    }
}
