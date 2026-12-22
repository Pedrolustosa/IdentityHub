using System.Net;
using IdentityHub.Application.Abstractions;
using IdentityHub.Infrastructure.Persistence;
using IdentityHub.Infrastructure.Services;
using IdentityHub.Infrastructure.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Moq;

namespace IdentityHub.Tests;

public class RegistrationClosedTests
{
    private const string NewEmail = "closed.member@identityhub.test";

    private static Task<HttpResponseMessage> RegisterAsync(HttpClient client, string email) =>
        ApiTestFactory.SendAsync(client, HttpMethod.Post, "/api/auth/register", new
        {
            fullName = "Closed Member",
            email,
            password = TestSecrets.NewPassword(),
            role = "User"
        });

    private static async Task<bool> OpenAsync(HttpClient client) =>
        (await ApiTestFactory.ReadAsync(
            await ApiTestFactory.SendAsync(client, HttpMethod.Get, "/api/auth/registration-options")))
        .GetProperty("open").GetBoolean();

    private static async Task<T> QueryAsync<T>(ApiTestFactory factory, Func<AppDbContext, Task<T>> query)
    {
        using var scope = factory.Services.CreateScope();
        return await query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private static RegistrationPolicy Policy(string environment, bool? publicEnabled)
    {
        var host = new Mock<IHostEnvironment>();
        host.Setup(item => item.EnvironmentName).Returns(environment);

        return new RegistrationPolicy(Options.Create(new RegistrationSettings { PublicEnabled = publicEnabled }), host.Object);
    }

    [Theory]
    [InlineData("Development", null, true)]
    [InlineData("Production", null, false)]
    [InlineData("Staging", null, false)]
    [InlineData("Production", true, true)]
    [InlineData("Development", false, false)]
    public void PublicRegistration_DefaultsByEnvironmentAndFollowsAnExplicitValue(
        string environment, bool? configured, bool expected) =>
        Assert.Equal(expected, Policy(environment, configured).PublicEnabled);

    [Fact]
    public async Task Production_ClosesRegistrationByDefault_WithTheSameAnswerForNewAndExistingEmails()
    {
        using var factory = new ApiTestFactory("Production");
        using var client = factory.CreateHttpsClient();
        var usersBefore = await QueryAsync(factory, context => context.Users.CountAsync());
        var auditsBefore = await QueryAsync(factory, context => context.AuditLogs.CountAsync());

        using var created = await RegisterAsync(client, NewEmail);
        using var existing = await RegisterAsync(client, TestSecrets.AdminEmail);

        Assert.All([created, existing], response => Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode));
        var first = await ApiTestFactory.ReadAsync(created);
        var second = await ApiTestFactory.ReadAsync(existing);
        Assert.Equal("registration_closed", first.GetProperty("code").GetString());
        Assert.Equal(first.GetProperty("code").GetString(), second.GetProperty("code").GetString());
        Assert.Equal(first.GetProperty("detail").GetString(), second.GetProperty("detail").GetString());
        Assert.Equal(usersBefore, await QueryAsync(factory, context => context.Users.CountAsync()));
        Assert.Equal(auditsBefore, await QueryAsync(factory, context => context.AuditLogs.CountAsync()));
        Assert.False(await OpenAsync(client));
    }

    [Fact]
    public async Task Development_KeepsRegistrationOpenByDefault()
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();

        Assert.True(await OpenAsync(client));
        Assert.Equal(HttpStatusCode.Created, (await RegisterAsync(client, NewEmail)).StatusCode);
    }

    [Fact]
    public async Task Production_OpenedWithConfirmation_AnswersTheSameAcceptedBodyForNewAndExistingEmails()
    {
        var emails = new RecordingEmailDispatcher();
        using var factory = new ApiTestFactory(
            "Production",
            new()
            {
                ["Registration:PublicEnabled"] = "true",
                ["Registration:RequireEmailConfirmation"] = "true"
            },
            services => services.AddSingleton<IEmailDispatcher>(emails));
        using var client = factory.CreateHttpsClient();

        using var created = await RegisterAsync(client, NewEmail);
        using var existing = await RegisterAsync(client, TestSecrets.AdminEmail);

        Assert.All([created, existing], response => Assert.Equal(HttpStatusCode.Accepted, response.StatusCode));
        Assert.Equal(await created.Content.ReadAsStringAsync(), await existing.Content.ReadAsStringAsync());
        Assert.True(await OpenAsync(client));
    }
}
