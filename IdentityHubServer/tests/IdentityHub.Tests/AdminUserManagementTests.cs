using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Text.Json;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Identity;
using IdentityHub.Infrastructure.Persistence;
using IdentityHub.Infrastructure.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IdentityHub.Tests;

public sealed class AdminUserManagementTests : IDisposable
{
    private readonly string password = TestSecrets.NewPassword();
    private readonly ConcurrentQueue<EmailMessage> emails = new();
    private readonly ApiTestFactory factory;
    private readonly HttpClient client;

    public AdminUserManagementTests() : this(new Dictionary<string, string?>())
    {
    }

    private AdminUserManagementTests(Dictionary<string, string?> overrides)
    {
        var settings = new Dictionary<string, string?>
        {
            ["SeedAdmin:RequirePasswordChange"] = "false",
            ["Registration:PublicEnabled"] = "false"
        };

        foreach (var (key, value) in overrides)
        {
            settings[key] = value;
        }

        factory = new ApiTestFactory(
            overrides: settings,
            configure: services => services.AddSingleton<IEmailDispatcher>(new RecordingDispatcher(emails)));
        client = factory.CreateHttpsClient();
    }

    public void Dispose()
    {
        client.Dispose();
        factory.Dispose();
    }

    private async Task<JsonElement> LoginBodyAsync(string email, string secret)
    {
        using var response = await ApiTestFactory.LoginAsync(client, email, secret);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return await ApiTestFactory.ReadAsync(response);
    }

    private async Task<string> TokenAsync(string email, string secret) =>
        (await LoginBodyAsync(email, secret)).GetProperty("auth").GetProperty("accessToken").GetString()!;

    private Task<string> AdminTokenAsync() => TokenAsync(TestSecrets.AdminEmail, factory.AdminPassword);

    private async Task<string> AdminIdAsync()
    {
        using var scope = factory.Services.CreateScope();

        return (await scope.ServiceProvider.GetRequiredService<IAccountService>().FindByEmailAsync(TestSecrets.AdminEmail))!.Id;
    }

    private async Task<(string UserId, string Token)> CreateManagerAsync(params string[] permissions)
    {
        var email = $"manager-{Guid.NewGuid():N}@example.test";
        string userId;

        using (var scope = factory.Services.CreateScope())
        {
            var identity = scope.ServiceProvider.GetRequiredService<IdentityService>();
            var role = await identity.CreateRoleAsync($"Mgr{Guid.NewGuid():N}"[..20], null, false, null, CancellationToken.None);
            await identity.SetRolePermissionsAsync(role.Value!.Id, permissions, CancellationToken.None);
            userId = (await identity.CreateUserAsync("Manager", email, null, password, Roles.User)).Value!.Id;
            await identity.AddToRoleAsync(userId, role.Value.Name);
            await identity.RemoveFromRoleAsync(userId, Roles.User);
            scope.ServiceProvider.GetRequiredService<IPermissionService>().Invalidate();
        }

        return (userId, await TokenAsync(email, password));
    }

    private async Task<string> CreateRoleAsync(params string[] permissions)
    {
        using var scope = factory.Services.CreateScope();
        var identity = scope.ServiceProvider.GetRequiredService<IdentityService>();
        var role = await identity.CreateRoleAsync($"Role{Guid.NewGuid():N}"[..20], null, false, null, CancellationToken.None);
        await identity.SetRolePermissionsAsync(role.Value!.Id, permissions, CancellationToken.None);
        scope.ServiceProvider.GetRequiredService<IPermissionService>().Invalidate();

        return role.Value.Name;
    }

    private async Task<(string UserId, string Email)> CreateMemberAsync(params string[] roles)
    {
        var email = $"member-{Guid.NewGuid():N}@example.test";
        using var scope = factory.Services.CreateScope();
        var identity = scope.ServiceProvider.GetRequiredService<IdentityService>();
        var userId = (await identity.CreateUserAsync("Member", email, null, password, Roles.User)).Value!.Id;

        foreach (var role in roles)
        {
            await identity.AddToRoleAsync(userId, role);
        }

        return (userId, email);
    }

    private async Task<string> EnableTwoFactorAsync(string email)
    {
        var token = await TokenAsync(email, password);
        using var setup = await ApiTestFactory.SendAsync(client, HttpMethod.Post, "/api/two-factor/setup", token: token);
        var sharedKey = (await ApiTestFactory.ReadAsync(setup)).GetProperty("sharedKey").GetString()!;
        using var enabled = await ApiTestFactory.SendAsync(
            client, HttpMethod.Post, "/api/two-factor/enable", new { code = AuditEndpointTests.Totp(sharedKey) }, token);
        Assert.Equal(HttpStatusCode.OK, enabled.StatusCode);

        return await RenewAsync(token);
    }

    private async Task<string> RenewAsync(string token)
    {
        var claims = new JwtSecurityTokenHandler().ReadJwtToken(token).Claims.ToList();
        using var scope = factory.Services.CreateScope();
        var user = await scope.ServiceProvider.GetRequiredService<IAccountService>()
            .FindByIdAsync(claims.Single(claim => claim.Type == "sub").Value);

        return scope.ServiceProvider.GetRequiredService<ITokenService>()
            .CreateAccessToken(user!, Guid.Parse(claims.Single(claim => claim.Type == "sid").Value)).Token;
    }

    private async Task<T> QueryAsync<T>(Func<AppDbContext, Task<T>> query)
    {
        using var scope = factory.Services.CreateScope();

        return await query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private Task<HttpResponseMessage> CreateAsync(string token, string email, string secret, params string[] roles) =>
        ApiTestFactory.SendAsync(
            client, HttpMethod.Post, "/api/users",
            new { fullName = "Provisioned User", email, phoneNumber = (string?)null, password = secret, roles }, token);

    private Task<HttpResponseMessage> ResetAsync(string token, string userId, string secret) =>
        ApiTestFactory.SendAsync(client, HttpMethod.Delete, $"/api/users/{userId}/two-factor", new { password = secret }, token);

    private static async Task AssertCodeAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, (await ApiTestFactory.ReadAsync(response)).GetProperty("code").GetString());
    }

    private Task<bool> ExistsAsync(string email) =>
        QueryAsync(context => context.Users.AnyAsync(user => user.NormalizedEmail == email.ToUpperInvariant()));

    private Task<string> AuditTableAsync() =>
        QueryAsync(async context => JsonSerializer.Serialize(await context.AuditLogs.AsNoTracking().ToListAsync()));

    [Fact]
    public async Task Create_WithRegistrationClosed_CreatesTheAccountWithAPendingPasswordChange()
    {
        var admin = await AdminTokenAsync();
        var temporary = TestSecrets.NewPassword();
        var email = "provisioned@example.test";
        var role = await CreateRoleAsync(Permissions.UsersRead);

        using var response = await CreateAsync(admin, email, temporary, Roles.User, role);
        var content = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.DoesNotContain(temporary, content);
        var body = JsonDocument.Parse(content).RootElement;
        Assert.Equal(email, body.GetProperty("email").GetString());
        Assert.Equal([role, Roles.User], body.GetProperty("roles").EnumerateArray().Select(item => item.GetString()!).Order());
        Assert.True(body.GetProperty("isActive").GetBoolean());
        Assert.False(body.GetProperty("twoFactorEnabled").GetBoolean());

        var login = await LoginBodyAsync(email, temporary);
        Assert.True(login.GetProperty("mustChangePassword").GetBoolean());
        var pending = login.GetProperty("auth").GetProperty("accessToken").GetString()!;
        using var blocked = await ApiTestFactory.SendAsync(client, HttpMethod.Get, "/api/sessions", token: pending);
        await AssertCodeAsync(blocked, HttpStatusCode.Forbidden, ErrorCodes.PasswordChangeRequired);

        var changed = TestSecrets.NewPassword();
        using var change = await ApiTestFactory.SendAsync(
            client, HttpMethod.Post, "/api/auth/change-password",
            new { currentPassword = temporary, newPassword = changed, confirmNewPassword = changed }, pending);
        Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);
        Assert.False((await LoginBodyAsync(email, changed)).GetProperty("mustChangePassword").GetBoolean());

        var audit = await QueryAsync(context => context.AuditLogs.AsNoTracking()
            .SingleAsync(log => log.Action == AuditAction.UserCreatedByAdmin));
        Assert.True(audit.Succeeded);
        Assert.Equal(body.GetProperty("id").GetString(), audit.TargetUserId);
        Assert.Equal(EmailMask.Mask(email), audit.TargetEmail);
        Assert.Equal($"roles {string.Join(',', new[] { role, Roles.User }.Order())}", audit.Details);
        Assert.DoesNotContain(email, JsonSerializer.Serialize(audit));
        Assert.DoesNotContain(temporary, await AuditTableAsync());
    }

    [Fact]
    public async Task Create_WithAUsedEmail_Returns409WithItsOwnCode()
    {
        var admin = await AdminTokenAsync();
        var (_, email) = await CreateMemberAsync();

        using var duplicate = await CreateAsync(admin, email.ToUpperInvariant(), TestSecrets.NewPassword(), Roles.User);

        await AssertCodeAsync(duplicate, HttpStatusCode.Conflict, ErrorCodes.UserAlreadyExists);
    }

    [Fact]
    public async Task Create_RejectsInvalidInputWithoutCreatingAnything()
    {
        var admin = await AdminTokenAsync();

        using (var weak = await CreateAsync(admin, "weak@example.test", "lowercaseonly", Roles.User))
        {
            await AssertCodeAsync(weak, HttpStatusCode.BadRequest, ErrorCodes.PasswordPolicy);
        }

        using (var unknown = await CreateAsync(admin, "unknown@example.test", TestSecrets.NewPassword(), "Ghost"))
        {
            await AssertCodeAsync(unknown, HttpStatusCode.BadRequest, ErrorCodes.RoleNotFound);
        }

        using (var none = await CreateAsync(admin, "none@example.test", TestSecrets.NewPassword()))
        {
            await AssertCodeAsync(none, HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);
        }

        using (var invalid = await CreateAsync(admin, "not-an-email", TestSecrets.NewPassword(), Roles.User))
        {
            await AssertCodeAsync(invalid, HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);
        }

        Assert.False(await ExistsAsync("weak@example.test"));
        Assert.False(await ExistsAsync("unknown@example.test"));
        Assert.False(await ExistsAsync("none@example.test"));
    }

    [Fact]
    public async Task Create_ByAManagerWhoIsNotAdmin_CannotGrantAdminOrPermissionsTheyLack()
    {
        var (managerId, manager) = await CreateManagerAsync(Permissions.UsersManage, Permissions.UsersRead);
        var stronger = await CreateRoleAsync(Permissions.RolesManage);
        var weaker = await CreateRoleAsync(Permissions.UsersRead);

        using (var admin = await CreateAsync(manager, "admin-made@example.test", TestSecrets.NewPassword(), Roles.Admin))
        {
            await AssertCodeAsync(admin, HttpStatusCode.Forbidden, ErrorCodes.AdminRoleRestricted);
        }

        using (var escalated = await CreateAsync(manager, "escalated@example.test", TestSecrets.NewPassword(), weaker, stronger))
        {
            await AssertCodeAsync(escalated, HttpStatusCode.Forbidden, ErrorCodes.PrivilegeEscalation);
        }

        Assert.False(await ExistsAsync("admin-made@example.test"));
        Assert.False(await ExistsAsync("escalated@example.test"));
        Assert.True(await QueryAsync(context => context.AuditLogs.AnyAsync(log =>
            log.Action == AuditAction.PrivilegeEscalationBlocked && log.ActorUserId == managerId && log.Details == stronger)));

        using var allowed = await CreateAsync(manager, "allowed@example.test", TestSecrets.NewPassword(), weaker);
        Assert.Equal(HttpStatusCode.Created, allowed.StatusCode);
    }

    [Fact]
    public async Task Create_WithoutUsersManage_IsForbidden()
    {
        var (_, reader) = await CreateManagerAsync(Permissions.UsersRead);

        using var response = await CreateAsync(reader, "reader-made@example.test", TestSecrets.NewPassword(), Roles.User);

        await AssertCodeAsync(response, HttpStatusCode.Forbidden, ErrorCodes.PermissionDenied);
        Assert.False(await ExistsAsync("reader-made@example.test"));
    }

    [Fact]
    public async Task Create_WhenTheAuditFails_LeavesNoAccountBehind()
    {
        var admin = await AdminTokenAsync();
        var temporary = TestSecrets.NewPassword();
        await QueryAsync(context => context.Database.ExecuteSqlRawAsync(AuditTestHost.BlockInserts));

        using var response = await CreateAsync(admin, "orphan@example.test", temporary, Roles.User);

        await AssertCodeAsync(response, HttpStatusCode.ServiceUnavailable, ErrorCodes.AuditUnavailable);
        Assert.False(await ExistsAsync("orphan@example.test"));
        Assert.False(await QueryAsync(context => context.UserRoles.AnyAsync(item =>
            !context.Users.Any(user => user.Id == item.UserId))));
    }

    [Fact]
    public async Task Create_WithEmailConfirmationRequired_LeavesTheAccountUnconfirmed()
    {
        using var confirmed = new AdminUserManagementTests(new() { ["Registration:RequireEmailConfirmation"] = "true" });
        await confirmed.CreateConfirmedScenarioAsync();
    }

    private async Task CreateConfirmedScenarioAsync()
    {
        var admin = await AdminTokenAsync();
        var temporary = TestSecrets.NewPassword();

        using var response = await CreateAsync(admin, "unconfirmed@example.test", temporary, Roles.User);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        Assert.False(await QueryAsync(context => context.Users
            .Where(user => user.NormalizedEmail == "UNCONFIRMED@EXAMPLE.TEST")
            .Select(user => user.EmailConfirmed)
            .SingleAsync()));
        Assert.Empty(emails);
        using var login = await ApiTestFactory.LoginAsync(client, "unconfirmed@example.test", temporary);
        await AssertCodeAsync(login, HttpStatusCode.Forbidden, ErrorCodes.EmailNotConfirmed);
    }

    [Fact]
    public async Task ResetTwoFactor_RemovesTheFactorAndEndsEveryAccessOfTheUser()
    {
        var admin = await AdminTokenAsync();
        var (userId, email) = await CreateMemberAsync();
        var access = await EnableTwoFactorAsync(email);
        string apiKey;

        var challenge = await LoginBodyAsync(email, password);
        Assert.True(challenge.GetProperty("requiresTwoFactor").GetBoolean());

        using (var me = await ApiTestFactory.SendAsync(client, HttpMethod.Get, "/api/users/me", token: access))
        {
            Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        }

        using (var key = await ApiTestFactory.SendAsync(client, HttpMethod.Post, "/api/api-keys", new { name = "Pipeline" }, access))
        {
            apiKey = (await ApiTestFactory.ReadAsync(key)).GetProperty("key").GetString()!;
        }

        using (var before = await ApiTestFactory.SendAsync(client, HttpMethod.Get, "/api/users/me", headers: ("X-Api-Key", apiKey)))
        {
            Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        }

        using var reset = await ResetAsync(admin, userId, factory.AdminPassword);
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = (await users.FindByIdAsync(userId))!;
            Assert.False(user.TwoFactorEnabled);
            Assert.Equal(0, await users.CountRecoveryCodesAsync(user));
            Assert.False(await scope.ServiceProvider.GetRequiredService<AppDbContext>().UserTokens
                .AnyAsync(token => token.UserId == userId && token.LoginProvider == ProtectedUserStore.InternalLoginProvider));
        }

        using (var key = await ApiTestFactory.SendAsync(client, HttpMethod.Get, "/api/users/me", headers: ("X-Api-Key", apiKey)))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, key.StatusCode);
        }

        using (var old = await ApiTestFactory.SendAsync(client, HttpMethod.Get, "/api/users/me", token: access))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, old.StatusCode);
        }

        Assert.False(await QueryAsync(context => context.RefreshTokens.AnyAsync(token => token.UserId == userId && token.RevokedAt == null)));
        var login = await LoginBodyAsync(email, password);
        Assert.False(login.GetProperty("requiresTwoFactor").GetBoolean());

        var logs = await QueryAsync(context => context.AuditLogs.AsNoTracking()
            .Where(log => log.TargetUserId == userId && log.Succeeded)
            .ToListAsync());
        var entry = Assert.Single(logs, log => log.Action == AuditAction.UserTwoFactorReset);
        Assert.Equal(await AdminIdAsync(), entry.ActorUserId);
        Assert.Equal(EmailMask.Mask(email), entry.TargetEmail);
        Assert.Matches(@"^recovery_codes 8; sessions \d+; api_keys 1$", entry.Details);
        Assert.Contains(logs, log => log.Action == AuditAction.ApiKeysRevoked && log.Details == "reason two_factor_reset; count 1");
        Assert.DoesNotContain(apiKey, await AuditTableAsync());
        Assert.DoesNotContain(factory.AdminPassword, await AuditTableAsync());

        var notice = Assert.Single(emails, message => message.Kind == EmailKind.TwoFactorReset);
        Assert.Equal(email, notice.To);
        Assert.Null(notice.Token);
        Assert.Null(notice.UserId);
    }

    [Fact]
    public async Task ResetTwoFactor_WithAWrongPassword_ChangesNothingAndThenBlocks()
    {
        var admin = await AdminTokenAsync();
        var (userId, email) = await CreateMemberAsync();
        await EnableTwoFactorAsync(email);
        var wrong = TestSecrets.NewPassword();

        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var failed = await ResetAsync(admin, userId, wrong);
            await AssertCodeAsync(failed, HttpStatusCode.BadRequest, ErrorCodes.InvalidPassword);
        }

        using var blocked = await ResetAsync(admin, userId, factory.AdminPassword);
        await AssertCodeAsync(blocked, HttpStatusCode.TooManyRequests, ErrorCodes.LoginTemporarilyBlocked);
        Assert.NotNull(blocked.Headers.RetryAfter);

        Assert.True((await LoginBodyAsync(email, password)).GetProperty("requiresTwoFactor").GetBoolean());
        Assert.False(await QueryAsync(context => context.AuditLogs.AnyAsync(log =>
            log.Action == AuditAction.UserTwoFactorReset && log.Succeeded)));
        Assert.Empty(emails);
        Assert.DoesNotContain(wrong, await AuditTableAsync());
    }

    [Fact]
    public async Task ResetTwoFactor_ValidatesTheTarget()
    {
        var admin = await AdminTokenAsync();
        var (withoutFactor, _) = await CreateMemberAsync();

        using (var own = await ResetAsync(admin, await AdminIdAsync(), factory.AdminPassword))
        {
            await AssertCodeAsync(own, HttpStatusCode.Conflict, ErrorCodes.CannotResetOwnTwoFactor);
        }

        using (var missing = await ResetAsync(admin, Guid.NewGuid().ToString(), factory.AdminPassword))
        {
            await AssertCodeAsync(missing, HttpStatusCode.NotFound, ErrorCodes.UserNotFound);
        }

        using (var disabled = await ResetAsync(admin, withoutFactor, factory.AdminPassword))
        {
            await AssertCodeAsync(disabled, HttpStatusCode.Conflict, ErrorCodes.TwoFactorNotEnabled);
        }

        Assert.Empty(emails);
    }

    [Theory]
    [InlineData("success", null)]
    [InlineData("wrong_password", ErrorCodes.InvalidPassword)]
    [InlineData("own_account", ErrorCodes.CannotResetOwnTwoFactor)]
    [InlineData("not_enabled", ErrorCodes.TwoFactorNotEnabled)]
    public async Task ResetTwoFactor_AlwaysAuditsTheMaskedEmailOfTheTarget(string scenario, string? code)
    {
        var admin = await AdminTokenAsync();
        var (userId, email) = scenario == "own_account"
            ? (await AdminIdAsync(), TestSecrets.AdminEmail)
            : await CreateMemberAsync();

        if (scenario is "success" or "wrong_password")
        {
            await EnableTwoFactorAsync(email);
        }

        using var response = await ResetAsync(
            admin, userId, scenario == "wrong_password" ? TestSecrets.NewPassword() : factory.AdminPassword);

        Assert.Equal(code is null, response.IsSuccessStatusCode);
        var entry = await QueryAsync(context => context.AuditLogs.AsNoTracking()
            .SingleAsync(log => log.Action == AuditAction.UserTwoFactorReset));
        Assert.Equal((userId, code is null), (entry.TargetUserId, entry.Succeeded));
        Assert.Equal(EmailMask.Mask(email), entry.TargetEmail);
        Assert.NotEqual(email, entry.TargetEmail);

        if (code is not null)
        {
            Assert.Equal(code, entry.Details);
        }
    }

    [Fact]
    public async Task ResetTwoFactor_ByAManagerWhoIsNotAdmin_FollowsThePrivilegeRules()
    {
        var (_, manager) = await CreateManagerAsync(Permissions.UsersManage, Permissions.UsersRead);
        var stronger = await CreateRoleAsync(Permissions.RolesManage);
        var (adminTarget, adminEmail) = await CreateMemberAsync(Roles.Admin);
        var (strongTarget, strongEmail) = await CreateMemberAsync(stronger);
        var (plainTarget, plainEmail) = await CreateMemberAsync();
        await EnableTwoFactorAsync(adminEmail);
        await EnableTwoFactorAsync(strongEmail);
        await EnableTwoFactorAsync(plainEmail);

        using (var admin = await ResetAsync(manager, adminTarget, password))
        {
            await AssertCodeAsync(admin, HttpStatusCode.Forbidden, ErrorCodes.AdminAccountRestricted);
        }

        using (var strong = await ResetAsync(manager, strongTarget, password))
        {
            await AssertCodeAsync(strong, HttpStatusCode.Forbidden, ErrorCodes.PrivilegeEscalation);
        }

        using var plain = await ResetAsync(manager, plainTarget, password);
        Assert.Equal(HttpStatusCode.NoContent, plain.StatusCode);
        Assert.True((await LoginBodyAsync(adminEmail, password)).GetProperty("requiresTwoFactor").GetBoolean());
        Assert.True((await LoginBodyAsync(strongEmail, password)).GetProperty("requiresTwoFactor").GetBoolean());
    }

    [Fact]
    public async Task ResetTwoFactor_WhenTheAuditFails_KeepsTheFactor()
    {
        var admin = await AdminTokenAsync();
        var (userId, email) = await CreateMemberAsync();
        await EnableTwoFactorAsync(email);
        await QueryAsync(context => context.Database.ExecuteSqlRawAsync(AuditTestHost.BlockInserts));

        using var response = await ResetAsync(admin, userId, factory.AdminPassword);

        await AssertCodeAsync(response, HttpStatusCode.ServiceUnavailable, ErrorCodes.AuditUnavailable);
        Assert.True(await QueryAsync(context => context.Users.Where(user => user.Id == userId)
            .Select(user => user.TwoFactorEnabled).SingleAsync()));
        Assert.Empty(emails);
    }

    private sealed class RecordingDispatcher(ConcurrentQueue<EmailMessage> sent) : IEmailDispatcher
    {
        public void Enqueue(EmailMessage message) => sent.Enqueue(message);
    }
}
