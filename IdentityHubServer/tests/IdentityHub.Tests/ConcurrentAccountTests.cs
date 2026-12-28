using System.Net;
using System.Text.Json;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Identity;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IdentityHub.Tests;

public sealed class ConcurrentAccountTests
{
    public enum Meeting
    {
        BeforeTheCheck,
        AfterTheCheck
    }

    private const string Email = "race@example.test";
    private const int Simultaneous = 8;

    private static ApiTestFactory CreateFactory(Gate gate, Dictionary<string, string?>? overrides = null) => new(
        overrides: new(overrides ?? []) { ["SeedAdmin:RequirePasswordChange"] = "false" },
        configure: services =>
        {
            services.AddScoped<IPasswordHasher<ApplicationUser>>(_ => new MeetingHasher(gate));
            services.AddScoped<IUserValidator<ApplicationUser>>(_ => new MeetingValidator(gate));
        });

    private static Task<HttpResponseMessage> RegisterAsync(HttpClient client, string email) =>
        ApiTestFactory.SendAsync(client, HttpMethod.Post, "/api/auth/register", new
        {
            fullName = "New User",
            email,
            password = TestSecrets.NewPassword(),
            role = "User"
        });

    private static async Task<List<(HttpStatusCode Status, string Body)>> RegisterAllAsync(HttpClient client)
    {
        var responses = await Task.WhenAll(
            Enumerable.Range(0, Simultaneous).Select(_ => Task.Run(() => RegisterAsync(client, Email))));
        var results = new List<(HttpStatusCode, string)>();

        foreach (var response in responses)
        {
            results.Add(await DescribeAsync(response));
        }

        return results;
    }

    private static async Task<(HttpStatusCode Status, string Body)> DescribeAsync(HttpResponseMessage response)
    {
        using (response)
        {
            var body = await ApiTestFactory.ReadAsync(response);

            return (response.StatusCode, string.Join(
                '|',
                body.EnumerateObject()
                    .Where(property => property.Name is not ("correlationId" or "traceId"))
                    .OrderBy(property => property.Name, StringComparer.Ordinal)
                    .Select(property => $"{property.Name}={property.Value.GetRawText()}")));
        }
    }

    private static async Task<int> CountAsync(ApiTestFactory factory)
    {
        using var scope = factory.Services.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.CountAsync(user => user.Email == Email);
    }

    [Theory]
    [InlineData(Meeting.BeforeTheCheck)]
    [InlineData(Meeting.AfterTheCheck)]
    public async Task SimultaneousRegistrations_AnswerLikeTheSequentialConflict(Meeting meeting)
    {
        var gate = new Gate();
        using var factory = CreateFactory(gate);
        using var client = factory.CreateHttpsClient();
        gate.Arm(meeting == Meeting.BeforeTheCheck ? GatePoint.Hash : GatePoint.Validate, Simultaneous);

        var results = await RegisterAllAsync(client);

        Assert.True(gate.Met);
        Assert.Single(results, result => result.Status == HttpStatusCode.Created);
        var sequential = await DescribeAsync(await RegisterAsync(client, Email));
        Assert.Equal(HttpStatusCode.Conflict, sequential.Status);
        Assert.Contains("registration_conflict", sequential.Body);
        Assert.Equal(
            Enumerable.Repeat(sequential, Simultaneous - 1), results.Where(result => result.Status != HttpStatusCode.Created));
        Assert.Equal(1, await CountAsync(factory));
    }

    [Fact]
    public async Task UserNameConflict_HasTheSameAnswerAsTheEmailConflict()
    {
        using var factory = CreateFactory(new Gate());
        using var client = factory.CreateHttpsClient();
        using (var response = await RegisterAsync(client, Email))
        {
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var created = await users.CreateAsync(
                new ApplicationUser { FullName = "Other", UserName = "name@example.test", Email = "other@example.test" });
            Assert.True(created.Succeeded);
        }

        var byEmail = await DescribeAsync(await RegisterAsync(client, Email));
        var byUserName = await DescribeAsync(await RegisterAsync(client, "name@example.test"));

        Assert.Equal(HttpStatusCode.Conflict, byEmail.Status);
        Assert.Equal(byEmail, byUserName);
    }

    [Theory]
    [InlineData(Meeting.BeforeTheCheck)]
    [InlineData(Meeting.AfterTheCheck)]
    public async Task SimultaneousRegistrations_WithEmailConfirmation_AllAnswerTheSame(Meeting meeting)
    {
        var gate = new Gate();
        using var factory = CreateFactory(gate, new() { ["Registration:RequireEmailConfirmation"] = "true" });
        using var client = factory.CreateHttpsClient();
        gate.Arm(meeting == Meeting.BeforeTheCheck ? GatePoint.Hash : GatePoint.Validate, Simultaneous);

        var results = await RegisterAllAsync(client);

        Assert.True(gate.Met);
        Assert.Equal(HttpStatusCode.Accepted, Assert.Single(results.Distinct()).Status);
        Assert.Equal(1, await CountAsync(factory));
    }

    [Fact]
    public async Task ClosedRegistration_StaysForbidden()
    {
        using var factory = CreateFactory(new Gate(), new() { ["Registration:PublicEnabled"] = "false" });
        using var client = factory.CreateHttpsClient();

        var result = Assert.Single((await RegisterAllAsync(client)).Distinct());

        Assert.Equal(HttpStatusCode.Forbidden, result.Status);
        Assert.Contains("registration_closed", result.Body);
        Assert.Equal(0, await CountAsync(factory));
    }

    [Fact]
    public async Task SimultaneousPasswordChanges_KeepTheWinnerAndReportTheConflict()
    {
        var gate = new Gate();
        using var factory = CreateFactory(gate);
        using var client = factory.CreateHttpsClient();
        var (_, token, _) = await ApiTestFactory.SignInAsync(client, TestSecrets.AdminEmail, factory.AdminPassword);
        string[] passwords = [TestSecrets.NewPassword(), TestSecrets.NewPassword()];
        gate.Arm(GatePoint.Verify, passwords.Length);

        var responses = await Task.WhenAll(
            passwords.Select(password => Task.Run(() => ChangeAsync(client, token, factory.AdminPassword, password))));

        Assert.True(gate.Met);
        var winner = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.NoContent);
        var loser = Assert.Single(responses, response => response != winner);
        Assert.Equal(HttpStatusCode.Conflict, loser.StatusCode);
        Assert.Equal("concurrent_update", await CodeAsync(loser));

        foreach (var (password, response) in passwords.Zip(responses))
        {
            using var login = await ApiTestFactory.LoginAsync(client, TestSecrets.AdminEmail, password);
            Assert.Equal(response == winner ? HttpStatusCode.OK : HttpStatusCode.Unauthorized, login.StatusCode);
        }

        using (var old = await ApiTestFactory.LoginAsync(client, TestSecrets.AdminEmail, factory.AdminPassword))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, old.StatusCode);
        }

        using var scope = factory.Services.CreateScope();
        var recorded = await scope.ServiceProvider.GetRequiredService<AppDbContext>().AuditLogs
            .Where(log => log.Action == AuditAction.PasswordChanged).Select(log => log.Succeeded).ToListAsync();
        Assert.Equal([false, true], recorded.Order());
    }

    [Fact]
    public async Task WeakNewPassword_IsStillAPolicyFailure()
    {
        using var factory = CreateFactory(new Gate());
        using var client = factory.CreateHttpsClient();
        var (_, token, _) = await ApiTestFactory.SignInAsync(client, TestSecrets.AdminEmail, factory.AdminPassword);

        using var response = await ChangeAsync(client, token, factory.AdminPassword, "alllowercase");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("password_policy", await CodeAsync(response));
    }

    private static Task<HttpResponseMessage> ChangeAsync(HttpClient client, string token, string current, string next) =>
        ApiTestFactory.SendAsync(
            client, HttpMethod.Post, "/api/auth/change-password",
            new { currentPassword = current, newPassword = next, confirmNewPassword = next }, token);

    private static async Task<string?> CodeAsync(HttpResponseMessage response) =>
        (await ApiTestFactory.ReadAsync(response)).GetProperty("code").GetString();

    private enum GatePoint
    {
        None,
        Hash,
        Validate,
        Verify
    }

    private sealed class Gate
    {
        private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);
        private TaskCompletionSource opened = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private GatePoint point;
        private int missing;

        public bool Met => opened.Task.IsCompletedSuccessfully;

        public void Arm(GatePoint where, int participants)
        {
            opened = new(TaskCreationOptions.RunContinuationsAsynchronously);
            missing = participants;
            point = where;
        }

        public Task ArriveAsync(GatePoint where)
        {
            if (point != where || Met)
            {
                return Task.CompletedTask;
            }

            if (Interlocked.Decrement(ref missing) == 0)
            {
                opened.SetResult();
            }

            return opened.Task.WaitAsync(Limit);
        }
    }

    private sealed class MeetingHasher(Gate gate) : PasswordHasher<ApplicationUser>
    {
        public override string HashPassword(ApplicationUser user, string password)
        {
            gate.ArriveAsync(GatePoint.Hash).GetAwaiter().GetResult();

            return base.HashPassword(user, password);
        }

        public override PasswordVerificationResult VerifyHashedPassword(
            ApplicationUser user, string hashedPassword, string providedPassword)
        {
            gate.ArriveAsync(GatePoint.Verify).GetAwaiter().GetResult();

            return base.VerifyHashedPassword(user, hashedPassword, providedPassword);
        }
    }

    private sealed class MeetingValidator(Gate gate) : IUserValidator<ApplicationUser>
    {
        public async Task<IdentityResult> ValidateAsync(UserManager<ApplicationUser> manager, ApplicationUser user)
        {
            await gate.ArriveAsync(GatePoint.Validate);

            return IdentityResult.Success;
        }
    }
}
