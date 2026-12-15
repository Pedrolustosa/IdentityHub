using System.Text.Json.Serialization;
using IdentityHub.Api.Authentication;
using IdentityHub.Api.Authorization;
using IdentityHub.Api.Configuration;
using IdentityHub.Api.Extensions;
using IdentityHub.Application;
using IdentityHub.Infrastructure;
using IdentityHub.Infrastructure.Persistence;
using IdentityHub.Infrastructure.Settings;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddJwtAuthentication(builder.Configuration);
builder.Services.AddCorsPolicy(builder.Configuration);
builder.Services.AddForwardedHeadersSupport(builder.Configuration, builder.Environment);
builder.Services.AddSwagger();
builder.Services.AddRateLimiting(builder.Configuration);
builder.Services.AddProblemDetails();
builder.Services.AddControllers(options => options.Filters.Add<PasswordChangeRequiredFilter>())
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddHsts(options =>
{
    options.MaxAge = TimeSpan.FromDays(180);
    options.IncludeSubDomains = false;
    options.Preload = false;
});

var app = builder.Build();

await StartupSecurityValidator.ValidateAsync(app.Services);
await DatabaseInitializer.InitializeAsync(app.Services);

if (ServiceCollectionExtensions.TrustsForwardedHeaders(app.Configuration, app.Environment))
{
    app.UseForwardedHeaders();
}
else
{
    app.Logger.LogWarning(
        "Forwarded headers are ignored because ForwardedHeaders:KnownProxies and ForwardedHeaders:KnownNetworks are empty.");
}

app.UseExceptionHandler(new ExceptionHandlerOptions
{
    StatusCodeSelector = exception => exception is BadHttpRequestException badRequest
        ? badRequest.StatusCode
        : StatusCodes.Status500InternalServerError
});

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
app.UseRateLimiter();
app.UseMiddleware<ApiKeyReadOnlyMiddleware>();
app.UseAuthorization();
app.MapControllers();

app.Run();

public partial class Program;
