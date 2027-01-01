using System.Text.Json.Serialization;
using IdentityHub.Api.Authentication;
using IdentityHub.Api.Authorization;
using IdentityHub.Api.Configuration;
using IdentityHub.Api.Extensions;
using IdentityHub.Api.Observability;
using IdentityHub.Api.Security;
using IdentityHub.Api.Validation;
using IdentityHub.Application;
using IdentityHub.Infrastructure;
using IdentityHub.Infrastructure.Identity;
using IdentityHub.Infrastructure.Oidc;
using IdentityHub.Infrastructure.Persistence;
using IdentityHub.Infrastructure.Security;
using IdentityHub.Infrastructure.Settings;
using IdentityHub.Infrastructure.Telemetry;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

builder.AddStructuredLogging();

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration, builder.Environment);
builder.Services.AddJwtAuthentication(builder.Configuration);
builder.Services.AddCorsPolicy(builder.Configuration);
builder.Services.AddRefreshCookie(builder.Configuration);
builder.Services.AddClientOrigin();
builder.Services.AddForwardedHeadersSupport(builder.Configuration, builder.Environment);
builder.Services.AddSwagger();
builder.Services.AddRateLimiting(builder.Configuration);
builder.Services.AddIdentityHubTelemetry(builder.Configuration, builder.Environment);
builder.Services.AddCorrelatedProblemDetails();
builder.Services.AddControllers(options =>
    {
        options.Filters.Add<PasswordChangeRequiredFilter>();
        options.Filters.Add<WellFormedTextFilter>();
    })
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddHsts(options =>
{
    options.MaxAge = TimeSpan.FromDays(180);
    options.IncludeSubDomains = false;
    options.Preload = false;
});

var app = builder.Build();

await StartupSecurityValidator.ValidateAsync(app.Services);
_ = app.Services.GetRequiredService<OidcKeyStore>().Keys;
_ = app.Services.GetRequiredService<PasswordDecoy>().Hash;
_ = app.Services.GetRequiredService<IdentityHubGauges>();
await DatabaseInitializer.InitializeAsync(app.Services);

foreach (var warning in StartupWarnings.Collect(app.Configuration, app.Environment.IsDevelopment()))
{
    app.Logger.LogWarning("{StartupWarning}", warning);
}

foreach (var (role, count) in await StartupWarnings.CollectPublicRolesAsync(app.Services))
{
    app.Logger.LogWarning(
        "{StartupWarning} role={Role} permissions={PermissionCount}", StartupWarnings.PublicRoleHasPermissions, role, count);
}

if (!app.Environment.IsDevelopment() && !app.Services.GetRequiredService<IOptions<BackupSettings>>().Value.Enabled)
{
    app.Logger.LogWarning("BACKUP_DISABLED");
}

DataProtectionSetup.LogUnprotectedKeysIfNeeded(
    app.Environment,
    app.Services.GetRequiredService<IOptions<DataProtectionSettings>>().Value,
    app.Logger);
DataProtectionSetup.ApplyKeyringPermissions(
    app.Services.GetRequiredService<DataProtectionPaths>(), app.Logger);

if (ServiceCollectionExtensions.TrustsForwardedHeaders(app.Configuration, app.Environment))
{
    app.UseForwardedHeaders();
}
else
{
    app.Logger.LogWarning(
        "Forwarded headers are ignored because ForwardedHeaders:KnownProxies and ForwardedHeaders:KnownNetworks are empty.");
}

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseMiddleware<RequestLoggingMiddleware>();

app.UseExceptionHandler(new ExceptionHandlerOptions
{
    StatusCodeSelector = exception => exception is BadHttpRequestException badRequest
        ? badRequest.StatusCode
        : StatusCodes.Status500InternalServerError
});

app.UseStatusCodePages();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseHttpsRedirection();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors();
app.UseWhen(
    context => context.Request.Path.StartsWithSegments("/connect/token"),
    branch => branch.UseRateLimiter(ServiceCollectionExtensions.CreateTokenEndpointRateLimiterOptions(
        app.Services.GetRequiredService<IOptions<RateLimitingSettings>>().Value)));
app.UseAuthentication();
app.UseMiddleware<UserLogScopeMiddleware>();
app.UseRateLimiter();
app.UseMiddleware<ApiKeyReadOnlyMiddleware>();
app.UseAuthorization();
app.MapControllers();
app.MapHealthEndpoints();

ApplicationVersion.Current.LogStarted(app.Logger, app.Environment);

app.Run();

public partial class Program;
