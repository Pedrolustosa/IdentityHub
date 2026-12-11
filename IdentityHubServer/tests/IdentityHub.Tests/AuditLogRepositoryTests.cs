using IdentityHub.Domain.Entities;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace IdentityHub.Tests;

public sealed class AuditLogRepositoryTests : IDisposable
{
    private static readonly DateTime BaseTime = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly SqliteConnection connection = new("DataSource=:memory:");
    private readonly AppDbContext context;
    private readonly AuditLogRepository repository;

    public AuditLogRepositoryTests()
    {
        connection.Open();
        context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        context.Database.EnsureCreated();
        repository = new AuditLogRepository(context);

        Add(AuditAction.LoginSuccess, "alice@identityhub.dev", null, true, BaseTime);
        Add(AuditAction.LoginFailed, "Alice@IdentityHub.dev", null, false, BaseTime.AddHours(1));
        Add(AuditAction.RoleAssigned, "admin@identityhub.dev", "bob@identityhub.dev", true, BaseTime.AddDays(1));
        Add(AuditAction.LoginFailed, "carol@identityhub.dev", null, false, BaseTime.AddDays(2));
        Add(AuditAction.Logout, "bob@identityhub.dev", null, true, BaseTime.AddDays(3));
        context.SaveChanges();
    }

    public void Dispose()
    {
        context.Dispose();
        connection.Dispose();
    }

    private void Add(AuditAction action, string actorEmail, string? targetEmail, bool succeeded, DateTime occurredAt)
    {
        context.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            Action = action,
            ActorEmail = actorEmail,
            TargetEmail = targetEmail,
            Succeeded = succeeded,
            OccurredAt = occurredAt
        });
    }

    private Task<Application.Responses.PagedResponse<Application.Dtos.AuditLogDto>> List(
        string? search = null, AuditAction? action = null, bool? succeeded = null,
        DateTime? from = null, DateTime? to = null, int page = 1, int pageSize = 20)
    {
        return repository.ListAsync(search, action, succeeded, from, to, page, pageSize, CancellationToken.None);
    }

    [Fact]
    public async Task List_FiltersByExactActorEmailIgnoringCase()
    {
        var result = await repository.ListAsync(
            null, null, null, null, null, 1, 20, CancellationToken.None, "ALICE@identityhub.dev");

        Assert.Equal(2, result.TotalCount);
        Assert.All(result.Items, item => Assert.Equal("alice@identityhub.dev", item.ActorEmail, ignoreCase: true));
    }

    [Fact]
    public async Task List_OrdersByOccurredAtDescending()
    {
        var result = await List();

        Assert.Equal(5, result.TotalCount);
        Assert.Equal(
            result.Items.Select(item => item.OccurredAt).OrderByDescending(value => value),
            result.Items.Select(item => item.OccurredAt));
        Assert.Equal(AuditAction.Logout, result.Items[0].Action);
        Assert.Equal(DateTimeKind.Utc, result.Items[0].OccurredAt.Kind);
    }

    [Fact]
    public async Task List_SearchMatchesActorOrTargetEmail_CaseInsensitive()
    {
        var alice = await List(search: "ALICE");
        var bob = await List(search: "bob@");

        Assert.Equal(2, alice.TotalCount);
        Assert.Equal(2, bob.TotalCount);
        Assert.Contains(bob.Items, item => item.TargetEmail == "bob@identityhub.dev");
    }

    [Fact]
    public async Task List_FiltersByActionAndSucceeded()
    {
        var failedLogins = await List(action: AuditAction.LoginFailed, succeeded: false);
        var successes = await List(succeeded: true);

        Assert.Equal(2, failedLogins.TotalCount);
        Assert.All(failedLogins.Items, item => Assert.Equal(AuditAction.LoginFailed, item.Action));
        Assert.Equal(3, successes.TotalCount);
    }

    [Fact]
    public async Task List_FiltersByInclusivePeriod()
    {
        var result = await List(from: BaseTime.AddHours(1), to: BaseTime.AddDays(2));

        Assert.Equal(3, result.TotalCount);
        Assert.All(result.Items, item =>
            Assert.InRange(item.OccurredAt, BaseTime.AddHours(1), BaseTime.AddDays(2)));
    }

    [Fact]
    public async Task List_Paginates()
    {
        var first = await List(page: 1, pageSize: 2);
        var last = await List(page: 3, pageSize: 2);

        Assert.Equal(2, first.Items.Count);
        Assert.Equal(5, first.TotalCount);
        Assert.Equal(3, first.TotalPages);
        Assert.Single(last.Items);
        Assert.Equal(AuditAction.LoginSuccess, last.Items[0].Action);
    }
}
