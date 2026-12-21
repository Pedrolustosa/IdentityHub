using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using IdentityHub.Api.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace IdentityHub.Tests;

public sealed class ApiTestFactory : WebApplicationFactory<Program>
{
    public const string RemoteIpHeader = "X-Test-Remote-Ip";

    private readonly string root = Path.Combine(Path.GetTempPath(), $"identityhub-api-{Guid.NewGuid():N}");
    private readonly string environment;
    private readonly Dictionary<string, string?> settings;
    private readonly Action<IServiceCollection>? configure;

    public ApiTestFactory(string environment = "Development", Dictionary<string, string?>? overrides = null,
        Action<IServiceCollection>? configure = null)
    {
        Directory.CreateDirectory(root);
        this.environment = environment;
        this.configure = configure;
        settings = TestSecrets.Settings(root, AdminPassword);

        if (environment != "Development")
        {
            Merge(TestSecrets.ProductionSettings());
        }

        Merge(overrides ?? []);
    }

    public string AdminPassword { get; } = TestSecrets.NewPassword();

    public string Host => environment == "Development" ? "localhost" : TestSecrets.ProductionHost;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);

        foreach (var (key, value) in settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IStartupFilter, RemoteIpStartupFilter>();
            configure?.Invoke(services);
        });
    }

    public HttpClient CreateHttpsClient() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri($"https://{Host}"),
        AllowAutoRedirect = false,
        HandleCookies = false
    });

    public static readonly (string Name, string Value) ClientHeader =
        (CookieCsrfGuard.HeaderName, CookieCsrfGuard.HeaderValue);

    public static IReadOnlyList<string> SetCookies(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values) ? values.ToList() : [];

    public static string? RefreshCookie(HttpResponseMessage response)
    {
        foreach (var header in SetCookies(response))
        {
            var pair = header.Split(';')[0];
            var separator = pair.IndexOf('=');

            if (separator > 0 && pair[..separator] == RefreshCookieOptions.SecureName)
            {
                return Uri.UnescapeDataString(pair[(separator + 1)..]);
            }
        }

        return null;
    }

    public static bool ClearsRefreshCookie(HttpResponseMessage response) =>
        RefreshCookie(response) == string.Empty
        && SetCookies(response).Any(header => header.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase));

    public static async Task<(JsonElement Body, string Access, string Refresh)> SignInAsync(
        HttpClient client, string email, string password)
    {
        using var response = await LoginAsync(client, email, password);
        var body = await ReadAsync(response);
        var refresh = RefreshCookie(response);

        if (response.StatusCode != HttpStatusCode.OK || string.IsNullOrEmpty(refresh))
        {
            throw new InvalidOperationException($"Sign-in failed with {(int)response.StatusCode}.");
        }

        return (body, body.GetProperty("auth").GetProperty("accessToken").GetString()!, refresh);
    }

    public static Task<HttpResponseMessage> RefreshAsync(
        HttpClient client, string? refreshCookie, params (string Name, string Value)[] headers) =>
        CookieCallAsync(client, "/api/auth/refresh-token", refreshCookie, null, headers);

    public static Task<HttpResponseMessage> LogoutAsync(
        HttpClient client, string? refreshCookie, string? token = null, params (string Name, string Value)[] headers) =>
        CookieCallAsync(client, "/api/auth/logout", refreshCookie, token, headers);

    private static Task<HttpResponseMessage> CookieCallAsync(
        HttpClient client, string url, string? refreshCookie, string? token, (string Name, string Value)[] headers)
    {
        var all = new List<(string Name, string Value)>();

        if (!headers.Any(header => header.Name == CookieCsrfGuard.HeaderName))
        {
            all.Add(ClientHeader);
        }

        if (refreshCookie is not null)
        {
            all.Add(("Cookie", $"{RefreshCookieOptions.SecureName}={Uri.EscapeDataString(refreshCookie)}"));
        }

        all.AddRange(headers.Where(header => header.Name != CookieCsrfGuard.HeaderName || header.Value.Length > 0));

        return SendAsync(client, HttpMethod.Post, url, null, token, [.. all]);
    }

    public static async Task<JsonElement> ReadAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    public static async Task<HttpResponseMessage> SendAsync(
        HttpClient client, HttpMethod method, string url, object? body = null, string? token = null,
        params (string Name, string Value)[] headers)
    {
        using var request = new HttpRequestMessage(method, url);

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        foreach (var (name, value) in headers)
        {
            request.Headers.Add(name, value);
        }

        return await client.SendAsync(request);
    }

    public static Task<HttpResponseMessage> LoginAsync(
        HttpClient client, string email, string password, params (string Name, string Value)[] headers) =>
        SendAsync(client, HttpMethod.Post, "/api/auth/login", new { email, password }, null, headers);

    private void Merge(Dictionary<string, string?> values)
    {
        foreach (var (key, value) in values)
        {
            settings[key] = value;
        }
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (disposing)
        {
            SqliteConnection.ClearAllPools();

            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    private sealed class RemoteIpStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, following) =>
            {
                if (context.Request.Headers.TryGetValue(RemoteIpHeader, out var address))
                {
                    context.Connection.RemoteIpAddress = IPAddress.Parse(address.ToString());
                }

                return following(context);
            });

            next(app);
        };
    }
}
