using IdentityHub.Application.Abstractions;
using IdentityHub.Domain.Entities;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Identity;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IdentityHub.Tests;

public sealed class PaginationOrderTests : IDisposable
{
    private static readonly DateTime Moment = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly int[] Shuffled = [4, 1, 6, 2, 7, 3, 5];

    private readonly SqliteConnection connection = new("DataSource=:memory:");
    private readonly AppDbContext context;

    public PaginationOrderTests()
    {
        connection.Open();
        context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        context.Database.EnsureCreated();
    }

    public void Dispose()
    {
        context.Dispose();
        connection.Dispose();
    }

    private static Guid IdFor(int value) => new($"00000000-0000-0000-0000-{value:D12}");

    private static async Task<List<T>> ReadAllPagesAsync<T>(int pageSize, Func<int, Task<IReadOnlyList<T>>> read)
    {
        var all = new List<T>();
        for (var page = 1; page <= (Shuffled.Length + pageSize - 1) / pageSize; page++)
        {
            all.AddRange(await read(page));
        }

        return all;
    }

    [Fact]
    public async Task AuditLogs_WithEqualTimes_PageInSequenceOrderWithoutRepeats()
    {
        foreach (var value in Shuffled)
        {
            context.AuditLogs.Add(new AuditLog
            {
                Id = IdFor(value),
                Action = AuditAction.LoginSuccess,
                ActorEmail = "tie@example.test",
                Succeeded = true,
                OccurredAt = Moment,
                Sequence = value
            });
            await context.SaveChangesAsync();
        }

        var repository = new AuditLogRepository(context);

        var read = await ReadAllPagesAsync(3, async page =>
            (await repository.ListAsync(null, null, null, null, null, page, 3, CancellationToken.None)).Items);

        Assert.Equal([7, 6, 5, 4, 3, 2, 1], read.Select(item => (int)item.Id.ToByteArray()[15]));
    }

    [Theory]
    [InlineData(null, new[] { 7, 6, 5, 4, 3, 2, 1 })]
    [InlineData("Pending", new[] { 1, 2, 3, 4, 5, 6, 7 })]
    [InlineData("Active", new[] { 1, 2, 3, 4, 5, 6, 7 })]
    public async Task AccessRequests_WithEqualSortValues_PageInIdOrderWithoutRepeats(string? status, int[] expected)
    {
        context.Users.Add(new ApplicationUser { Id = "requester", UserName = "requester", FullName = "Requester" });
        context.Users.Add(new ApplicationUser { Id = "decider", UserName = "decider", FullName = "Decider" });
        foreach (var value in Shuffled)
        {
            var request = AccessRequest.Create(
                IdFor(value), "requester", "requester@example.test", $"role-{value}", "Role", 4, "A reason long enough.", Moment);
            if (status == "Active")
            {
                Assert.True(request.Approve("decider", null, null, 4, Moment));
            }

            context.AccessRequests.Add(request);
            await context.SaveChangesAsync();
        }

        var repository = new AccessRequestRepository(context);

        var read = await ReadAllPagesAsync(3, async page =>
            (await repository.ListAsync(status, null, null, Moment.AddHours(1), Moment.AddHours(-1), page, 3,
                CancellationToken.None)).Items);

        Assert.Equal(expected, read.Select(item => (int)item.Id.ToByteArray()[15]));
    }

    [Fact]
    public async Task Users_WithEqualNames_PageInIdOrderWithoutRepeats()
    {
        using var factory = new ApiTestFactory();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            foreach (var value in Shuffled)
            {
                db.Users.Add(new ApplicationUser
                {
                    Id = $"tie-{value}",
                    UserName = $"tie-{value}",
                    Email = $"tie-{value}@example.test",
                    FullName = "Tied Name"
                });
                await db.SaveChangesAsync();
            }
        }

        using var listing = factory.Services.CreateScope();
        var identity = listing.ServiceProvider.GetRequiredService<IAccountService>();

        var read = await ReadAllPagesAsync(3, async page =>
            (await identity.ListUsersAsync("tied name", null, null, page, 3, CancellationToken.None)).Items);

        Assert.Equal(Enumerable.Range(1, 7).Select(value => $"tie-{value}"), read.Select(item => item.Id));
    }
}
