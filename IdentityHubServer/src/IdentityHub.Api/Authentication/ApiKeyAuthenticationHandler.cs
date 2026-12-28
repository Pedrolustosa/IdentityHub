using System.Security.Claims;
using System.Text.Encodings.Web;
using IdentityHub.Api.Extensions;
using IdentityHub.Application.Abstractions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace IdentityHub.Api.Authentication;

public class ApiKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IApiKeyRepository apiKeys,
    IApiKeyGenerator generator,
    IAccountService accountService)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string FailureMessage = "Invalid API key.";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(ApiKeyAuthenticationDefaults.HeaderName, out var values))
        {
            return AuthenticateResult.NoResult();
        }

        var key = values.ToString().Trim();

        if (key.Length == 0 || key.Length > 256)
        {
            return AuthenticateResult.Fail(FailureMessage);
        }

        var cancellationToken = Context.RequestAborted;
        var apiKey = await apiKeys.GetByHashAsync(generator.ComputeHash(key), cancellationToken);
        var now = DateTime.UtcNow;

        if (apiKey is null || !apiKey.IsActive(now))
        {
            return AuthenticateResult.Fail(FailureMessage);
        }

        var user = await accountService.FindByIdAsync(apiKey.UserId);

        if (user is null || !await accountService.IsActiveAsync(user.Id))
        {
            return AuthenticateResult.Fail(FailureMessage);
        }

        var claims = new List<Claim>
        {
            new("sub", user.Id),
            new("email", user.Email),
            new("name", user.FullName),
            new(ApiKeyAuthenticationDefaults.AuthMethodClaim, ApiKeyAuthenticationDefaults.AuthMethodValue),
            new(ApiKeyAuthenticationDefaults.ApiKeyIdClaim, apiKey.Id.ToString()),
            new(ApiKeyAuthenticationDefaults.ScopeClaim, apiKey.Scope.ToString())
        };

        claims.AddRange(user.Roles.Select(role => new Claim("role", role)));

        if (apiKey.TryRecordUsage(now, Context.GetClientIp()))
        {
            try
            {
                await apiKeys.SaveChangesAsync(cancellationToken);
            }
            catch (Exception exception)
                when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                Logger.LogWarning(
                    "API_KEY_USAGE_NOT_RECORDED exception={ExceptionType}", exception.GetType().Name);
            }
        }

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name, "name", "role"));

        return AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.Headers.Append(HeaderNames.WWWAuthenticate, ApiKeyAuthenticationDefaults.Scheme);

        return Task.CompletedTask;
    }
}
