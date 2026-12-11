using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Identity;
using IdentityHub.Infrastructure.Persistence;
using IdentityHub.Infrastructure.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace IdentityHub.Tests;

public sealed class AuditServiceTests : IDisposable
{
    private readonly SqliteConnection connection = new("DataSource=:memory:");

    public AuditServiceTests()
    {
        connection.Open();
    }

    public void Dispose()
    {
        connection.Dispose();
    }

    private AppDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);

    private static AuditEntry Entry(string? actorUserId = null, string? details = null) =>
        new(AuditAction.LoginSuccess, actorUserId, null, null, null, "203.0.113.10", "agent", details, true);

    [Fact]
    public async Task Record_ResolvesActorEmailAndTruncatesDetails()
    {
        await using var context = CreateContext();
        await context.Database.EnsureCreatedAsync();
        context.Users.Add(new ApplicationUser { Id = "user-1", UserName = "a@identityhub.dev", Email = "a@identityhub.dev", FullName = "A" });
        await context.SaveChangesAsync();

        await new AuditService(context, NullLogger<AuditService>.Instance)
            .RecordAsync(Entry("user-1", new string('x', 1500)), CancellationToken.None);

        var log = await context.AuditLogs.SingleAsync();
        Assert.Equal("a@identityhub.dev", log.ActorEmail);
        Assert.Equal(AuditService.DetailsMaxLength, log.Details!.Length);
    }

    [Fact]
    public async Task Record_WhenStorageFails_DoesNotThrowAndLeavesNothingPending()
    {
        await using var context = CreateContext();

        var exception = await Record.ExceptionAsync(() =>
            new AuditService(context, NullLogger<AuditService>.Instance).RecordAsync(Entry(), CancellationToken.None));

        Assert.Null(exception);
        Assert.Empty(context.ChangeTracker.Entries());
    }
}
