using System.Text.Json.Serialization;
using IdentityHub.Api.Authentication;
using IdentityHub.Api.Extensions;
using IdentityHub.Application;
using IdentityHub.Infrastructure;
using IdentityHub.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddJwtAuthentication(builder.Configuration);
builder.Services.AddCorsPolicy(builder.Configuration);
builder.Services.AddForwardedHeadersSupport(builder.Configuration);
builder.Services.AddSwagger();
builder.Services.AddRateLimiting();
builder.Services.AddProblemDetails();
builder.Services.AddControllers()
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddHsts(options =>
{
    options.MaxAge = TimeSpan.FromDays(180);
    options.IncludeSubDomains = false;
    options.Preload = false;
});

var app = builder.Build();

await DatabaseInitializer.InitializeAsync(app.Services);

app.UseForwardedHeaders();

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
    branch => branch.UseRateLimiter(ServiceCollectionExtensions.CreateTokenEndpointRateLimiterOptions()));
app.UseAuthentication();
app.UseRateLimiter();
app.UseMiddleware<ApiKeyReadOnlyMiddleware>();
app.UseAuthorization();
app.MapControllers();

app.Run();

public partial class Program;
