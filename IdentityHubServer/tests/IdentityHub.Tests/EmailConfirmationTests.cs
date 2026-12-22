using System.Net;
using System.Text.Json;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Services;
using IdentityHub.Infrastructure.Identity;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace IdentityHub.Tests;

public class EmailConfirmationTests
{
    private const string NewEmail = "new.member@identityhub.test";

    private readonly RecordingEmailDispatcher emails = new();
    private readonly CountingPasswordHasher hasher = new();

    private ApiTestFactory CreateFactory(
        bool requireConfirmation = true, Dictionary<string, string?>? overrides = null,
        Action<IServiceCollection>? configure = null)
    {
        var settings = overrides ?? [];
        settings["Registration:RequireEmailConfirmation"] = requireConfirmation.ToString();

        return new ApiTestFactory(overrides: settings, configure: services =>
        {
            services.AddSingleton<IEmailDispatcher>(emails);
            services.AddSingleton<IPasswordHasher<ApplicationUser>>(hasher);
            configure?.Invoke(services);
        });
    }

    private static Task<HttpResponseMessage> RegisterAsync(HttpClient client, string email, string? password = null) =>
        ApiTestFactory.SendAsync(client, HttpMethod.Post, "/api/auth/register", new
        {
            fullName = "New Member",
            email,
            password = password ?? TestSecrets.NewPassword(),
            role = "User",
            language = "pt"
        });

    private static Task<HttpResponseMessage> ConfirmAsync(HttpClient client, string userId, string token) =>
        ApiTestFactory.SendAsync(client, HttpMethod.Post, "/api/auth/confirm-email", new { userId, token });

    private static Task<HttpResponseMessage> ResendAsync(HttpClient client, string email) =>
        ApiTestFactory.SendAsync(client, HttpMethod.Post, "/api/auth/resend-confirmation", new { email, language = "en" });

    private static async Task<string> ProblemAsync(HttpResponseMessage response)
    {
        var body = await ApiTestFactory.ReadAsync(response);
        return $"{(int)response.StatusCode} {body.GetProperty("code").GetString()} {body.GetProperty("detail").GetString()}";
    }

    private static async Task<ApplicationUser> FindUserAsync(ApiTestFactory factory, string email)
    {
        using var scope = factory.Services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByEmailAsync(email))!;
    }

    private async Task<(string Password, EmailMessage Message)> RegisterNewAsync(HttpClient client, string email = NewEmail)
    {
        var password = TestSecrets.NewPassword();
        Assert.Equal(HttpStatusCode.Accepted, (await RegisterAsync(client, email, password)).StatusCode);

        return (password, emails.Messages.Last(message => message.To == email && message.Kind == EmailKind.EmailConfirmation));
    }

    [Fact]
    public async Task Register_AnswersTheSameForNewAndExistingEmails()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateHttpsClient();

        var hashesBefore = hasher.Hashes;
        var created = await RegisterAsync(client, NewEmail);
        var newHashes = hasher.Hashes - hashesBefore;

        hashesBefore = hasher.Hashes;
        var existing = await RegisterAsync(client, TestSecrets.AdminEmail);
        var existingHashes = hasher.Hashes - hashesBefore;

        Assert.Equal(HttpStatusCode.Accepted, created.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, existing.StatusCode);
        Assert.Equal(await created.Content.ReadAsStringAsync(), await existing.Content.ReadAsStringAsync());
        Assert.Equal((1, 1), (newHashes, existingHashes));
    }

    [Fact]
    public async Task Register_CreatesAnUnconfirmedAccountAndQueuesTheRightEmails()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateHttpsClient();

        await RegisterAsync(client, NewEmail);
        await RegisterAsync(client, TestSecrets.AdminEmail);

        var user = await FindUserAsync(factory, NewEmail);
        Assert.False(user.EmailConfirmed);
        Assert.Collection(
            emails.Messages,
            message =>
            {
                Assert.Equal((EmailKind.EmailConfirmation, NewEmail, user.Id, "pt"),
                    (message.Kind, message.To, message.UserId, message.Language));
                Assert.False(string.IsNullOrEmpty(message.Token));
            },
            message => Assert.Equal(
                (EmailKind.RegistrationAttempt, TestSecrets.AdminEmail, (string?)null),
                (message.Kind, message.To, message.Token)));
    }

    [Fact]
    public async Task Register_WithAWeakPassword_IsRejectedForNewAndExistingEmails()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateHttpsClient();

        var created = await RegisterAsync(client, NewEmail, "weakpassword");
        var existing = await RegisterAsync(client, TestSecrets.AdminEmail, "weakpassword");

        Assert.Equal(HttpStatusCode.BadRequest, created.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, existing.StatusCode);
        Assert.Equal(
            (await ApiTestFactory.ReadAsync(created)).GetProperty("detail").GetString(),
            (await ApiTestFactory.ReadAsync(existing)).GetProperty("detail").GetString());
        Assert.Empty(emails.Messages);
    }

    [Fact]
    public async Task Login_BeforeConfirmation_IsRefusedOnlyWithTheRightPassword()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateHttpsClient();
        var (password, _) = await RegisterNewAsync(client);

        var correct = await ApiTestFactory.LoginAsync(client, NewEmail, password);
        var wrong = await ApiTestFactory.LoginAsync(client, NewEmail, "Wrong-Password-1");

        Assert.Equal("403 email_not_confirmed The email address has not been confirmed.", await ProblemAsync(correct));
        Assert.Equal("401 invalid_credentials Invalid email or password.", await ProblemAsync(wrong));
    }

    [Fact]
    public async Task Confirm_WithTheTokenFromTheEmail_UnlocksTheLoginOnlyOnce()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateHttpsClient();
        var (password, message) = await RegisterNewAsync(client);

        var confirmed = await ConfirmAsync(client, message.UserId!, message.Token!);
        var reused = await ConfirmAsync(client, message.UserId!, message.Token!);

        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
        Assert.True((await FindUserAsync(factory, NewEmail)).EmailConfirmed);
        Assert.Equal(HttpStatusCode.OK, (await ApiTestFactory.LoginAsync(client, NewEmail, password)).StatusCode);
        Assert.Equal("400 invalid_confirmation_token Invalid or expired confirmation link.", await ProblemAsync(reused));
    }

    [Fact]
    public async Task Confirm_WithAnInvalidTokenOrUser_GetsTheSameGenericAnswer()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateHttpsClient();
        var (_, message) = await RegisterNewAsync(client);

        var wrongToken = await ProblemAsync(await ConfirmAsync(client, message.UserId!, "CfDJ8-not-a-token"));
        var otherPurpose = await ProblemAsync(await ConfirmAsync(client, message.UserId!, await ResetTokenAsync(factory)));
        var unknownUser = await ProblemAsync(await ConfirmAsync(client, Guid.NewGuid().ToString(), message.Token!));

        Assert.Equal("400 invalid_confirmation_token Invalid or expired confirmation link.", wrongToken);
        Assert.Equal(wrongToken, otherPurpose);
        Assert.Equal(wrongToken, unknownUser);
        Assert.False((await FindUserAsync(factory, NewEmail)).EmailConfirmed);
    }

    [Fact]
    public async Task Confirm_WithAnExpiredToken_IsRejected()
    {
        using var factory = CreateFactory(configure: services =>
            services.Configure<DataProtectionTokenProviderOptions>(options => options.TokenLifespan = TimeSpan.FromSeconds(-1)));
        using var client = factory.CreateHttpsClient();
        var (_, message) = await RegisterNewAsync(client);

        Assert.Equal(
            "400 invalid_confirmation_token Invalid or expired confirmation link.",
            await ProblemAsync(await ConfirmAsync(client, message.UserId!, message.Token!)));
    }

    [Fact]
    public async Task Resend_AnswersTheSameAndQueuesOnlyForUnconfirmedAccounts()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateHttpsClient();
        await RegisterNewAsync(client);
        emails.Clear();

        var pending = await ResendAsync(client, NewEmail);
        var unknown = await ResendAsync(client, "ghost@identityhub.test");

        Assert.All([pending, unknown], response => Assert.Equal(HttpStatusCode.Accepted, response.StatusCode));
        Assert.Equal(await pending.Content.ReadAsStringAsync(), await unknown.Content.ReadAsStringAsync());
        var message = Assert.Single(emails.Messages);
        Assert.Equal((EmailKind.EmailConfirmation, NewEmail), (message.Kind, message.To));
    }

    [Fact]
    public async Task Resend_ForAnAlreadyConfirmedAccount_QueuesNothing()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateHttpsClient();
        var (_, message) = await RegisterNewAsync(client);
        await ConfirmAsync(client, message.UserId!, message.Token!);
        emails.Clear();

        Assert.Equal(HttpStatusCode.Accepted, (await ResendAsync(client, NewEmail)).StatusCode);
        Assert.Empty(emails.Messages);
    }

    [Fact]
    public async Task Resend_IsRateLimited()
    {
        using var factory = CreateFactory(overrides: new() { ["RateLimiting:ResendConfirmation:PermitLimit"] = "1" });
        using var client = factory.CreateHttpsClient();

        Assert.Equal(HttpStatusCode.Accepted, (await ResendAsync(client, NewEmail)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await ResendAsync(client, "ghost@identityhub.test")).StatusCode);
    }

    [Fact]
    public async Task Confirm_IsRateLimited()
    {
        using var factory = CreateFactory(overrides: new() { ["RateLimiting:ConfirmEmail:PermitLimit"] = "1" });
        using var client = factory.CreateHttpsClient();

        Assert.Equal(HttpStatusCode.BadRequest, (await ConfirmAsync(client, "user", "token")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await ConfirmAsync(client, "user", "token")).StatusCode);
    }

    [Fact]
    public async Task ResetPassword_ConfirmsTheEmailOfALegacyAccount()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateHttpsClient();
        await RegisterNewAsync(client);
        var newPassword = TestSecrets.NewPassword();
        string token;

        using (var scope = factory.Services.CreateScope())
        {
            var identity = scope.ServiceProvider.GetRequiredService<IdentityService>();
            token = (await identity.GeneratePasswordResetTokenAsync((await identity.FindByEmailAsync(NewEmail))!.Id))!;
        }

        var reset = await ApiTestFactory.SendAsync(
            client, HttpMethod.Post, "/api/auth/reset-password", new { email = NewEmail, token, newPassword });

        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        Assert.True((await FindUserAsync(factory, NewEmail)).EmailConfirmed);
        Assert.Equal(HttpStatusCode.OK, (await ApiTestFactory.LoginAsync(client, NewEmail, newPassword)).StatusCode);
    }

    [Fact]
    public async Task FailedReset_DoesNotConfirmTheEmail()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateHttpsClient();
        await RegisterNewAsync(client);

        var reset = await ApiTestFactory.SendAsync(
            client, HttpMethod.Post, "/api/auth/reset-password",
            new { email = NewEmail, token = "invalid", newPassword = TestSecrets.NewPassword() });

        Assert.Equal(HttpStatusCode.BadRequest, reset.StatusCode);
        Assert.False((await FindUserAsync(factory, NewEmail)).EmailConfirmed);
    }

    [Fact]
    public async Task SeedAdmin_SignsInWithoutAConfirmedEmail()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateHttpsClient();

        Assert.False((await FindUserAsync(factory, TestSecrets.AdminEmail)).EmailConfirmed);
        Assert.Equal(
            HttpStatusCode.OK, (await ApiTestFactory.LoginAsync(client, TestSecrets.AdminEmail, factory.AdminPassword)).StatusCode);
    }

    [Fact]
    public async Task AuditEvents_UseOnlyTheMaskedEmail()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateHttpsClient();
        var (_, message) = await RegisterNewAsync(client);
        await ConfirmAsync(client, message.UserId!, message.Token!);
        await RegisterAsync(client, TestSecrets.AdminEmail);

        using var scope = factory.Services.CreateScope();
        var logs = await scope.ServiceProvider.GetRequiredService<AppDbContext>().AuditLogs.AsNoTracking()
            .Where(log => log.Action == AuditAction.EmailConfirmed || log.Action == AuditAction.RegistrationAttemptExistingEmail)
            .ToListAsync();

        Assert.Equal(2, logs.Count);
        var confirmed = Assert.Single(logs, log => log.Action == AuditAction.EmailConfirmed);
        Assert.Equal(("n***@identityhub.test", message.UserId), (confirmed.ActorEmail, confirmed.ActorUserId));
        var attempt = Assert.Single(logs, log => log.Action == AuditAction.RegistrationAttemptExistingEmail);
        Assert.Equal(("r***@identityhub.test", (string?)null), (attempt.TargetEmail, attempt.ActorEmail));
        Assert.All(logs, log =>
        {
            var text = JsonSerializer.Serialize(log);
            Assert.DoesNotContain(NewEmail, text);
            Assert.DoesNotContain(TestSecrets.AdminEmail, text);
            Assert.DoesNotContain(message.Token!, text);
        });
    }

    [Fact]
    public async Task RegistrationOptions_TellTheClientWhetherConfirmationIsRequired()
    {
        foreach (var required in new[] { false, true })
        {
            using var factory = CreateFactory(required);
            using var client = factory.CreateHttpsClient();

            using var json = JsonDocument.Parse(await client.GetStringAsync("/api/auth/registration-options"));

            Assert.Equal(required, json.RootElement.GetProperty("requireEmailConfirmation").GetBoolean());
            Assert.Equal(["User"], json.RootElement.GetProperty("roles").EnumerateArray().Select(item => item.GetString()));
        }
    }

    [Fact]
    public async Task Disabled_KeepsTheCurrentRegistration()
    {
        using var factory = CreateFactory(requireConfirmation: false);
        using var client = factory.CreateHttpsClient();
        var password = TestSecrets.NewPassword();

        var created = await RegisterAsync(client, NewEmail, password);
        var duplicate = await RegisterAsync(client, NewEmail);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Empty(emails.Messages);
        Assert.Equal(HttpStatusCode.OK, (await ApiTestFactory.LoginAsync(client, NewEmail, password)).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await ResendAsync(client, NewEmail)).StatusCode);
        Assert.Empty(emails.Messages);
    }

    [Theory]
    [InlineData("Production", "true", false, true)]
    [InlineData("Production", "true", true, false)]
    [InlineData("Production", "false", false, false)]
    [InlineData("Production", null, false, false)]
    [InlineData("Development", "true", false, false)]
    public void EnumerationWarning_AppearsOutsideDevelopmentWhenRegistrationIsOpenWithoutConfirmation(
        string environment, string? publicEnabled, bool requireConfirmation, bool expected)
    {
        var logs = new CapturingLoggerProvider();
        using var factory = new ApiTestFactory(
            environment,
            new()
            {
                ["Registration:RequireEmailConfirmation"] = requireConfirmation.ToString(),
                ["Registration:PublicEnabled"] = publicEnabled
            },
            services => services.AddSingleton<ILoggerProvider>(logs));
        using var client = factory.CreateHttpsClient();

        Assert.Equal(
            expected,
            logs.Logs.Any(log => log.Message == "REGISTRATION_ENUMERATION_OPEN" && log.Level == LogLevel.Warning));
    }

    private static async Task<string> ResetTokenAsync(ApiTestFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var identity = scope.ServiceProvider.GetRequiredService<IdentityService>();

        return (await identity.GeneratePasswordResetTokenAsync((await identity.FindByEmailAsync(NewEmail))!.Id))!;
    }
}
