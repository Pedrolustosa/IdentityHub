using System.Net;
using System.Text.Json;
using IdentityHub.Application.Abstractions;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Persistence;
using IdentityHub.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IdentityHub.Tests;

public sealed class AccessRequestConcurrencyTests
{
    private const string UserEmail = "member@example.test";
    private const int Simultaneous = 6;
    private const int MaxPending = 3;

    private static ApiTestFactory CreateFactory(Action<IServiceCollection>? configure = null) => new(
        overrides: new()
        {
            ["SeedAdmin:RequirePasswordChange"] = "false",
            ["AccessRequests:MaxPendingPerUser"] = MaxPending.ToString()
        },
        configure: services =>
        {
            services.AddScoped<IAccessRequestRepository, SlowCheckRepository>();
            configure?.Invoke(services);
        });

    private static async Task<JsonElement> SendAsync(
        HttpClient client, HttpMethod method, string url, string token, object? body = null)
    {
        using var response = await ApiTestFactory.SendAsync(client, method, url, body, token);
        Assert.True(response.IsSuccessStatusCode, $"{method} {url}: {(int)response.StatusCode}");

        return await ApiTestFactory.ReadAsync(response);
    }

    private static async Task<string> CreateRoleAsync(HttpClient client, string admin, string name)
    {
        var role = await SendAsync(
            client, HttpMethod.Post, "/api/roles", admin, new { name, isRequestable = true, maxGrantHours = 4 });
        var id = role.GetProperty("id").GetString()!;
        using var permissions = await ApiTestFactory.SendAsync(
            client, HttpMethod.Put, $"/api/roles/{id}/permissions", new { permissions = new[] { Permissions.AuditRead } }, admin);
        Assert.True(permissions.IsSuccessStatusCode);

        return id;
    }

    private static async Task<(string Admin, string User, Func<Task<string>> SignInAsync)> SignInAsync(
        ApiTestFactory factory, HttpClient client)
    {
        var password = TestSecrets.NewPassword();

        using (var scope = factory.Services.CreateScope())
        {
            var created = await scope.ServiceProvider.GetRequiredService<IdentityService>()
                .CreateUserAsync("Member", UserEmail, null, password, Roles.User);
            Assert.True(created.IsSuccess, created.Error);
        }

        var (_, admin, _) = await ApiTestFactory.SignInAsync(client, TestSecrets.AdminEmail, factory.AdminPassword);
        async Task<string> SignInUserAsync() => (await ApiTestFactory.SignInAsync(client, UserEmail, password)).Access;

        return (admin, await SignInUserAsync(), SignInUserAsync);
    }

    private static Task<HttpResponseMessage> RequestAsync(HttpClient client, string token, string roleId) =>
        ApiTestFactory.SendAsync(
            client, HttpMethod.Post, "/api/access-requests",
            new { roleId, hours = 2, reason = "Investigating incident 42" }, token);

    private static async Task<List<(HttpStatusCode Status, JsonElement Body)>> RequestAllAsync(
        HttpClient client, string token, IEnumerable<string> roleIds)
    {
        var responses = await Task.WhenAll(roleIds.Select(roleId => Task.Run(() => RequestAsync(client, token, roleId))));
        var results = new List<(HttpStatusCode, JsonElement)>();

        foreach (var response in responses)
        {
            using (response)
            {
                results.Add((response.StatusCode, await ApiTestFactory.ReadAsync(response)));
            }
        }

        return results;
    }

    private static string Describe(JsonElement problem) => string.Join(
        '|',
        problem.EnumerateObject()
            .Where(property => property.Name is not ("correlationId" or "traceId"))
            .OrderBy(property => property.Name, StringComparer.Ordinal)
            .Select(property => $"{property.Name}={property.Value.GetRawText()}"));

    private static async Task<T> QueryAsync<T>(ApiTestFactory factory, Func<AppDbContext, Task<T>> query)
    {
        using var scope = factory.Services.CreateScope();

        return await query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private static async Task AssertOneOpenAsync(ApiTestFactory factory, HttpClient client, string user, string role)
    {
        var results = await RequestAllAsync(client, user, Enumerable.Repeat(role, Simultaneous));

        Assert.Single(results, result => result.Status == HttpStatusCode.Created);
        var conflicts = results.Where(result => result.Status == HttpStatusCode.Conflict).ToList();
        Assert.Equal(Simultaneous - 1, conflicts.Count);
        Assert.All(conflicts, result => Assert.Equal("request_already_open", result.Body.GetProperty("code").GetString()));

        using var sequential = await RequestAsync(client, user, role);
        Assert.Equal(HttpStatusCode.Conflict, sequential.StatusCode);
        var expected = Describe(await ApiTestFactory.ReadAsync(sequential));
        Assert.All(conflicts, result => Assert.Equal(expected, Describe(result.Body)));
        Assert.Equal(1, await QueryAsync(factory, context => context.AccessRequests.CountAsync()));
    }

    [Fact]
    public async Task SimultaneousRequestsForTheSameRole_CreateOnlyOne()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateHttpsClient();
        var (admin, user, _) = await SignInAsync(factory, client);

        await AssertOneOpenAsync(factory, client, user, await CreateRoleAsync(client, admin, "Support"));
    }

    [Fact]
    public async Task WithoutTheLock_TheIndexStillKeepsOnlyOne()
    {
        using var factory = CreateFactory(services => services.AddSingleton<IAccessRequestLock, OpenLock>());
        using var client = factory.CreateHttpsClient();
        var (admin, user, _) = await SignInAsync(factory, client);

        await AssertOneOpenAsync(factory, client, user, await CreateRoleAsync(client, admin, "Support"));

        var verified = await SendAsync(client, HttpMethod.Post, "/api/audit-logs/verify", admin);
        Assert.True(verified.GetProperty("verified").GetBoolean());
    }

    [Fact]
    public async Task SimultaneousRequestsForDifferentRoles_RespectThePendingLimit()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateHttpsClient();
        var (admin, user, _) = await SignInAsync(factory, client);
        var roles = new List<string>();

        for (var index = 0; index < Simultaneous; index++)
        {
            roles.Add(await CreateRoleAsync(client, admin, $"Support {index}"));
        }

        var results = await RequestAllAsync(client, user, roles);

        Assert.Equal(MaxPending, results.Count(result => result.Status == HttpStatusCode.Created));
        var refused = results.Where(result => result.Status != HttpStatusCode.Created).ToList();
        Assert.All(refused, result => Assert.Equal("too_many_pending", result.Body.GetProperty("code").GetString()));
        Assert.Equal(
            MaxPending,
            await QueryAsync(
                factory, context => context.AccessRequests.CountAsync(item => item.Status == AccessRequestStatus.Pending)));
    }

    [Fact]
    public async Task RevokingTheOnlyGrant_RemovesTheAccess()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateHttpsClient();
        var (admin, user, signInAsync) = await SignInAsync(factory, client);
        var role = await CreateRoleAsync(client, admin, "Support");
        await RequestAllAsync(client, user, [role, role, role]);
        var pending = await QueryAsync(factory, context => context.AccessRequests.AsNoTracking().SingleAsync());
        Task<int> VersionAsync() => QueryAsync(
            factory, context => context.Users.Where(item => item.Id == pending.RequesterId).Select(item => item.TokenVersion).SingleAsync());

        async Task<HttpStatusCode> ReadAuditAsync(string token)
        {
            using var response = await ApiTestFactory.SendAsync(client, HttpMethod.Get, "/api/audit-logs", token: token);
            return response.StatusCode;
        }

        await SendAsync(client, HttpMethod.Post, $"/api/access-requests/{pending.Id}/approve", admin, new { hours = 1 });
        user = await signInAsync();
        Assert.Equal(HttpStatusCode.OK, await ReadAuditAsync(user));

        var duplicates = await RequestAllAsync(client, user, [role, role]);
        Assert.All(duplicates, result => Assert.Equal("request_already_open", result.Body.GetProperty("code").GetString()));
        var version = await VersionAsync();

        await SendAsync(client, HttpMethod.Post, $"/api/access-requests/{pending.Id}/revoke", admin, new { });

        Assert.Equal(version + 1, await VersionAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, await ReadAuditAsync(user));
        Assert.Equal(HttpStatusCode.Forbidden, await ReadAuditAsync(await signInAsync()));
    }

    private sealed class OpenLock : IAccessRequestLock, IDisposable
    {
        public Task<IDisposable> AcquireAsync(string requesterId, CancellationToken cancellationToken) =>
            Task.FromResult<IDisposable>(this);

        public void Dispose()
        {
        }
    }

    private sealed class SlowCheckRepository(AppDbContext context) : AccessRequestRepository(context), IAccessRequestRepository
    {
        async Task<int> IAccessRequestRepository.CountPendingByRequesterAsync(
            string requesterId, DateTime pendingCutoff, CancellationToken cancellationToken)
        {
            var count = await CountPendingByRequesterAsync(requesterId, pendingCutoff, cancellationToken);
            await Task.Delay(TimeSpan.FromMilliseconds(300), cancellationToken);

            return count;
        }
    }
}
