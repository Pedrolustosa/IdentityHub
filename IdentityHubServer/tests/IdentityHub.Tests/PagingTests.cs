using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text.Json;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.AccessRequest.Handler;
using IdentityHub.Application.Features.AccessRequest.Query;
using IdentityHub.Application.Requests;
using IdentityHub.Domain.Constants;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace IdentityHub.Tests;

public class PagingTests
{
    private static readonly string[] Listings =
    [
        "/api/users",
        "/api/audit-logs",
        "/api/access-requests",
        $"/api/access/permissions/{Permissions.UsersRead}/holders"
    ];

    [Theory]
    [InlineData(1, 50, 0)]
    [InlineData(3, 20, 40)]
    [InlineData(Paging.MaxPage, 100, 9_999_900)]
    [InlineData(int.MaxValue, 1, int.MaxValue - 1)]
    public void Offset_ReturnsTheItemsToSkip(int page, int pageSize, int expected) =>
        Assert.Equal(expected, Paging.Offset(page, pageSize));

    [Theory]
    [InlineData(int.MaxValue, 2)]
    [InlineData(int.MaxValue, 50)]
    [InlineData(99_999_999, 100)]
    [InlineData(0, 10)]
    [InlineData(int.MinValue, 10)]
    public void Offset_RejectsPagesItCannotRepresent(int page, int pageSize) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Paging.Offset(page, pageSize));

    [Fact]
    public void ListingRequests_LimitThePageToTheSameRange()
    {
        var pages = typeof(ListUsersRequest).Assembly.GetTypes()
            .Where(type => type.Namespace == typeof(ListUsersRequest).Namespace)
            .SelectMany(type => type.GetConstructors())
            .SelectMany(constructor => constructor.GetParameters())
            .Where(parameter => parameter.Name == "Page")
            .ToList();

        Assert.Equal(Listings.Length, pages.Count);
        Assert.All(pages, page =>
        {
            var range = Assert.IsType<RangeAttribute>(Assert.Single(page.GetCustomAttributes(typeof(RangeAttribute), false)));
            Assert.Equal((1, Paging.MaxPage), ((int)range.Minimum, (int)range.Maximum));
        });
    }

    [Fact]
    public async Task Listings_RefuseAPageOutsideTheRangeAsTheyRefuseZero()
    {
        using var factory = new ApiTestFactory(overrides: new() { ["SeedAdmin:RequirePasswordChange"] = "false" });
        using var client = factory.CreateHttpsClient();
        var (_, access, _) = await ApiTestFactory.SignInAsync(client, TestSecrets.AdminEmail, factory.AdminPassword);

        foreach (var path in Listings)
        {
            var zero = await GetAsync(client, $"{path}?page=0", access);
            Assert.Equal(HttpStatusCode.BadRequest, zero.Status);
            Assert.False(string.IsNullOrEmpty(zero.Body.GetProperty("code").GetString()));

            foreach (var page in new[] { Paging.MaxPage + 1, int.MaxValue })
            {
                var refused = await GetAsync(client, $"{path}?page={page}", access);
                Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
                Assert.Equal(zero.Body.GetProperty("code").GetString(), refused.Body.GetProperty("code").GetString());
            }

            var last = await GetAsync(client, $"{path}?page={Paging.MaxPage}", access);
            Assert.Equal(HttpStatusCode.OK, last.Status);
            Assert.Equal(0, last.Body.GetProperty("items").GetArrayLength());
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(Paging.MaxPage + 1)]
    public async Task AccessRequestsHandler_RefusesPagesOutsideTheRange(int page)
    {
        var handler = new ListAccessRequestsQueryHandler(
            Mock.Of<IAccessRequestRepository>(MockBehavior.Strict), Mock.Of<IRoleService>(MockBehavior.Strict), TimeProvider.System);

        var result = await handler.HandleAsync(new ListAccessRequestsQuery(null, null, null, page, 10, 24), CancellationToken.None);

        Assert.Equal((ErrorKind.Validation, ErrorCodes.InvalidPage), (result.Kind, result.Code));
    }

    [Fact]
    public async Task Repositories_ThrowInsteadOfReturningTheFirstPage()
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        context.Database.EnsureCreated();
        using var factory = new ApiTestFactory();
        using var scope = factory.Services.CreateScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IAccountService>();
        var snapshots = scope.ServiceProvider.GetRequiredService<IAccessSnapshotReader>();
        var now = DateTime.UtcNow;

        Func<Task>[] calls =
        [
            () => new AuditLogRepository(context).ListAsync(null, null, null, null, null, int.MaxValue, 20, CancellationToken.None),
            () => new AccessRequestRepository(context).ListAsync(null, null, null, now, now, int.MaxValue, 10, CancellationToken.None),
            () => accounts.ListUsersAsync(null, null, null, int.MaxValue, 10, CancellationToken.None),
            () => snapshots.ListUsersInRolesAsync([Roles.Admin], int.MaxValue, 10, CancellationToken.None)
        ];

        foreach (var call in calls)
        {
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(call);
        }
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> GetAsync(HttpClient client, string path, string access)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new("Bearer", access);
        using var response = await client.SendAsync(request);
        return (response.StatusCode, await ApiTestFactory.ReadAsync(response));
    }
}
