using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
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
        AllowAutoRedirect = false
    });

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
