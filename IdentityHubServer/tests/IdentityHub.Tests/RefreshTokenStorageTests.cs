using IdentityHub.Domain.Security;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IdentityHub.Tests;

public class RefreshTokenStorageTests
{
    [Fact]
    public async Task LoginAndRefresh_PersistOnlyTheHashNeverThePlaintext()
    {
        using var factory = new ApiTestFactory(overrides: new() { ["SeedAdmin:RequirePasswordChange"] = "false" });
        using var client = factory.CreateHttpsClient();
        using var login = await ApiTestFactory.LoginAsync(client, TestSecrets.AdminEmail, factory.AdminPassword);
        var refresh = ApiTestFactory.RefreshCookie(login)!;
        var hash = RefreshTokenHasher.Hash(refresh);

        await AssertStoredHashOnlyAsync(factory, refresh, hash);

        using var renewed = await ApiTestFactory.RefreshAsync(client, refresh);
        var next = ApiTestFactory.RefreshCookie(renewed)!;

        await AssertStoredHashOnlyAsync(factory, refresh, hash);
        await AssertStoredHashOnlyAsync(factory, next, RefreshTokenHasher.Hash(next));
    }

    private static async Task AssertStoredHashOnlyAsync(ApiTestFactory factory, string plaintext, string expectedHash)
    {
        using var scope = factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var rows = await context.RefreshTokens.AsNoTracking().ToListAsync();

        Assert.Contains(rows, row => row.TokenHash == expectedHash);
        Assert.All(rows, row =>
        {
            Assert.NotEqual(plaintext, row.TokenHash);
            Assert.Null(row.GetType().GetProperty("Token"));
            Assert.Null(row.GetType().GetProperty("ReplacedByToken"));
        });

        await using var command = context.Database.GetDbConnection().CreateCommand();
        await context.Database.OpenConnectionAsync();
        command.CommandText = "SELECT * FROM RefreshTokens";
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            for (var index = 0; index < reader.FieldCount; index++)
            {
                var value = reader.IsDBNull(index) ? null : reader.GetValue(index)?.ToString();
                Assert.NotEqual(plaintext, value);
            }
        }
    }
}
