using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Application.Features.Auth.Handler;
using IdentityHub.Application.Features.Users.Commands;
using IdentityHub.Application.Features.Users.Handler;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Entities;
using IdentityHub.Infrastructure.Identity;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace IdentityHub.Tests;

public sealed class TokenVersionTests : IDisposable
{
    private readonly AuditTestHost host = new();

    public void Dispose() => host.Dispose();

    private Task<string> CreateUserAsync(string email = "member@example.test") => host.ScopedAsync(async services =>
    {
        var roles = services.GetRequiredService<RoleManager<ApplicationRole>>();

        foreach (var role in new[] { Roles.User, "Support" })
        {
            if (!await roles.RoleExistsAsync(role))
            {
                await roles.CreateAsync(new ApplicationRole(role));
            }
        }

        var created = await services.GetRequiredService<IAccountService>()
            .CreateUserAsync("Member", email, null, TestSecrets.NewPassword(), Roles.User);

        return created.Value!.Id;
    });

    private int ReadVersion(string userId)
    {
        using var scope = host.Services.CreateScope();

        return scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .Users.Where(user => user.Id == userId).Select(user => user.TokenVersion).Single();
    }

    private Task<Result<Unit>> AssignAsync(string userId, ISessionInvalidator sessions) => host.ScopedAsync(services =>
        new AssignRoleCommandHandler(
            services.GetRequiredService<IAccountService>(),
            services.GetRequiredService<IRoleService>(),
            services.GetRequiredService<IPrivilegePolicy>(),
            services.GetRequiredService<ITokenVersionService>(),
            sessions,
            services.GetRequiredService<IAuditedTransaction>(),
            services.GetRequiredService<IAuditFailureRecorder>())
            .HandleAsync(
                new AssignRoleCommand(userId, "Support", "admin-1", [Roles.Admin], true, null, null),
                CancellationToken.None));

    [Fact]
    public async Task Change_IncrementsInTheTransactionAndInvalidatesAfterTheCommit()
    {
        var userId = await CreateUserAsync();
        var seen = new List<(string Event, int Version)>();

        var result = await AssignAsync(userId, new SessionFakes(item => seen.Add((item, ReadVersion(userId)))));

        Assert.True(result.IsSuccess);
        Assert.Equal([($"invalidate {userId}", 1)], seen);
    }

    [Fact]
    public async Task Change_ThatCannotBeAudited_KeepsTheVersionAndTheCache()
    {
        var userId = await CreateUserAsync();
        await host.SqlAsync(AuditTestHost.BlockInserts);
        var seen = new List<string>();

        var result = await AssignAsync(userId, new SessionFakes(seen.Add));

        Assert.Equal(ErrorCodes.AuditUnavailable, result.Code);
        Assert.Equal(0, ReadVersion(userId));
        Assert.Empty(seen);
    }

    [Fact]
    public async Task Change_ThatFails_DoesNotIncrement()
    {
        var credentialService = new Mock<ICredentialService>();
        credentialService.Setup(service => service.VerifyCurrentPasswordAsync(
                "user-1", "old", It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure(ErrorKind.Validation, "Invalid.", ErrorCodes.InvalidPassword));
        var audit = new Mock<IAuditService>();
        var seen = new List<string>();
        var fakes = new SessionFakes(seen.Add);

        await new ChangePasswordCommandHandler(
            credentialService.Object, Mock.Of<IRefreshTokenRepository>(), fakes, fakes, fakes, fakes,
            new FakeAuditedTransaction(audit.Object), new AuditFailureRecorder(audit.Object), TestMetrics.None)
            .HandleAsync(new ChangePasswordCommand("user-1", "old", "new", null, null), CancellationToken.None);

        Assert.Empty(seen);
    }

    [Fact]
    public async Task IncrementForRole_AffectsOnlyItsMembers()
    {
        var member = await CreateUserAsync();
        var other = await CreateUserAsync("other@example.test");
        await AssignAsync(member, new SessionFakes());

        var affected = await host.ScopedAsync(async services =>
        {
            var roleId = await services.GetRequiredService<AppDbContext>().Roles
                .Where(role => role.Name == "Support").Select(role => role.Id).SingleAsync();

            return await services.GetRequiredService<ITokenVersionService>()
                .IncrementForRoleAsync(roleId, CancellationToken.None);
        });

        Assert.Equal([member], affected);
        Assert.Equal(2, ReadVersion(member));
        Assert.Equal(0, ReadVersion(other));
    }

    [Fact]
    public async Task ConcurrentUserUpdate_NeverRestoresAnOldVersion()
    {
        var userId = await CreateUserAsync();

        var updated = await host.ScopedAsync(async services =>
        {
            var users = services.GetRequiredService<UserManager<ApplicationUser>>();
            var stale = (await users.FindByIdAsync(userId))!;
            await host.ScopedAsync(async others =>
            {
                await others.GetRequiredService<ITokenVersionService>().IncrementForUserAsync(userId, CancellationToken.None);
                return true;
            });
            stale.FullName = "Renamed";

            return (await users.UpdateAsync(stale)).Succeeded;
        });

        Assert.True(updated);
        Assert.Equal(1, ReadVersion(userId));
    }

    [Fact]
    public async Task Rotation_OfASessionRevokedMeanwhile_IsRefused()
    {
        var userId = await CreateUserAsync();
        var sessionId = Guid.NewGuid();
        RefreshToken Token(string value) => TestEntities.RefreshToken(
            id: Guid.NewGuid(),
            userId: userId,
            sessionId: sessionId,
            tokenHash: IdentityHub.Domain.Security.RefreshTokenHasher.Hash(value),
            expiresAt: DateTime.UtcNow.AddDays(1));

        await host.QueryAsync(context =>
        {
            context.RefreshTokens.Add(Token("first"));
            return context.SaveChangesAsync();
        });

        var rotated = await host.ScopedAsync(async services =>
        {
            var repository = services.GetRequiredService<IRefreshTokenRepository>();
            var stored = await repository.GetByHashAsync(
                IdentityHub.Domain.Security.RefreshTokenHasher.Hash("first"), CancellationToken.None);
            await host.ScopedAsync(others => others.GetRequiredService<IRefreshTokenRepository>()
                .RevokeSessionAsync(userId, sessionId, CancellationToken.None));
            var successor = Token("second");
            await repository.AddAsync(successor, CancellationToken.None);
            stored!.MarkReplaced(successor.Id, DateTime.UtcNow);

            return await repository.TrySaveChangesAsync(CancellationToken.None);
        });

        Assert.False(rotated);
        Assert.Empty(await host.ScopedAsync(services => services.GetRequiredService<IRefreshTokenRepository>()
            .GetActiveByUserAsync(userId, CancellationToken.None)));
    }
}
