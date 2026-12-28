using System.Net;
using IdentityHub.Application.Common;
using IdentityHub.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace IdentityHub.Tests;

public sealed class TwoFactorSingleUseTests : IDisposable
{
    private static readonly (HttpStatusCode, string?) Refused = (HttpStatusCode.Unauthorized, ErrorCodes.InvalidTwoFactorCode);

    private readonly TwoFactorTestHost host = new();

    public void Dispose() => host.Dispose();

    private async Task<HttpStatusCode> SignInAsync(string code) =>
        (await host.CompleteAsync(await host.ChallengeAsync(), code)).Status;

    [Fact]
    public async Task SameCode_OpensOnlyOneSession_AndTheNextOneIsAccepted()
    {
        var (_, _, sharedKey) = await host.CreateUserWithTwoFactorAsync();
        var code = host.NextCode(sharedKey);
        var challenge = await host.ChallengeAsync();

        Assert.Equal(HttpStatusCode.OK, (await host.CompleteAsync(challenge, code)).Status);
        Assert.Equal(Refused, await host.CompleteAsync(challenge, code));
        Assert.Equal(Refused, await host.CompleteAsync(await host.ChallengeAsync(), code));
        Assert.Equal(HttpStatusCode.OK, await SignInAsync(host.NextCode(sharedKey)));
    }

    [Fact]
    public async Task SimultaneousRequestsWithTheSameCode_HaveExactlyOneWinner()
    {
        var (_, _, sharedKey) = await host.CreateUserWithTwoFactorAsync();

        for (var round = 0; round < 5; round++)
        {
            var challenges = new[] { await host.ChallengeAsync(), await host.ChallengeAsync() };
            var code = host.NextCode(sharedKey);

            var outcomes = await Task.WhenAll(
                challenges.Select(challenge => Task.Run(() => host.CompleteAsync(challenge, code))));

            Assert.Single(outcomes, outcome => outcome.Status == HttpStatusCode.OK);
            Assert.Single(outcomes, outcome => outcome == Refused);
        }
    }

    [Theory]
    [InlineData(-2, false)]
    [InlineData(-1, true)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public async Task CodesWithinOneStep_AreAcceptedOnce(int stepOffset, bool accepted)
    {
        var (_, _, sharedKey) = await host.CreateUserWithTwoFactorAsync();
        host.AdvanceSteps(10);
        var code = host.Code(sharedKey, stepOffset);

        Assert.Equal(accepted ? HttpStatusCode.OK : HttpStatusCode.Unauthorized, await SignInAsync(code));
        Assert.Equal(HttpStatusCode.Unauthorized, await SignInAsync(code));
    }

    [Fact]
    public async Task StepBeforeTheLastAcceptedOne_IsRefused()
    {
        var (_, _, sharedKey) = await host.CreateUserWithTwoFactorAsync();
        host.AdvanceSteps(10);

        Assert.Equal(HttpStatusCode.OK, await SignInAsync(host.Code(sharedKey, 1)));
        Assert.Equal(HttpStatusCode.Unauthorized, await SignInAsync(host.Code(sharedKey)));
        Assert.Equal(HttpStatusCode.Unauthorized, await SignInAsync(host.Code(sharedKey, -1)));
        host.AdvanceSteps(1);
        Assert.Equal(HttpStatusCode.Unauthorized, await SignInAsync(host.Code(sharedKey)));
        Assert.Equal(HttpStatusCode.OK, await SignInAsync(host.NextCode(sharedKey)));
    }

    [Fact]
    public async Task ReusedCode_CountsTowardsTheBlock()
    {
        var (userId, _, sharedKey) = await host.CreateUserWithTwoFactorAsync();
        var code = host.NextCode(sharedKey);
        var challenge = await host.ChallengeAsync();
        Assert.Equal(HttpStatusCode.OK, (await host.CompleteAsync(challenge, code)).Status);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            Assert.Equal(Refused, await host.CompleteAsync(challenge, code));
        }

        Assert.Equal(
            (HttpStatusCode.TooManyRequests, ErrorCodes.LoginTemporarilyBlocked),
            await host.CompleteAsync(challenge, host.NextCode(sharedKey)));
        Assert.Equal(5, await host.QueryAsync(context => context.AuditLogs.CountAsync(
            log => log.ActorUserId == userId && log.Action == AuditAction.TwoFactorLoginFailed)));
    }

    [Fact]
    public async Task CodeUsedToEnable_IsRefusedInEveryOtherFlow()
    {
        var (_, token, sharedKey) = await host.CreateUserWithTwoFactorAsync();
        var used = host.Code(sharedKey);

        using var regenerated = await host.SendAsync("/api/two-factor/recovery-codes", new { code = used }, token);
        using var disabled = await host.SendAsync("/api/two-factor/disable", new { password = host.Password, code = used }, token);

        Assert.Equal(
            (HttpStatusCode.BadRequest, ErrorCodes.InvalidTwoFactorCode), await TwoFactorTestHost.OutcomeAsync(regenerated));
        Assert.Equal(
            (HttpStatusCode.BadRequest, ErrorCodes.InvalidTwoFactorCode), await TwoFactorTestHost.OutcomeAsync(disabled));
        Assert.Equal(Refused, await host.CompleteAsync(await host.ChallengeAsync(), used));

        await host.SendOkAsync(
            HttpMethod.Post, "/api/two-factor/disable", new { password = host.Password, code = host.NextCode(sharedKey) }, token);
    }

    [Fact]
    public async Task NewKey_AcceptsItsFirstCodeInTheSameStep()
    {
        var (userId, token, sharedKey) = await host.CreateUserWithTwoFactorAsync();
        Assert.NotNull(await host.LastStepAsync(userId));

        await host.SendOkAsync(
            HttpMethod.Post, "/api/two-factor/disable", new { password = host.Password, code = host.NextCode(sharedKey) }, token);
        Assert.Null(await host.LastStepAsync(userId));

        token = (await ApiTestFactory.SignInAsync(host.Client, TwoFactorTestHost.Email, host.Password)).Access;
        var newKey = await host.SetupAsync(token);
        using var enabled = await host.SendAsync("/api/two-factor/enable", new { code = host.Code(newKey) }, token);

        Assert.Equal(HttpStatusCode.OK, enabled.StatusCode);
        Assert.NotNull(await host.LastStepAsync(userId));
    }

    [Fact]
    public async Task Setup_ClearsTheLastStep()
    {
        var (userId, token) = await host.CreateUserAsync();
        await host.QueryAsync(context => context.Users.Where(user => user.Id == userId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(user => user.TwoFactorLastStep, long.MaxValue)));

        var sharedKey = await host.SetupAsync(token);

        Assert.Null(await host.LastStepAsync(userId));
        using var enabled = await host.SendAsync("/api/two-factor/enable", new { code = host.Code(sharedKey) }, token);
        Assert.Equal(HttpStatusCode.OK, enabled.StatusCode);
    }

    [Fact]
    public async Task AdminReset_ClearsTheLastStep()
    {
        var (userId, _, _) = await host.CreateUserWithTwoFactorAsync();

        await host.SendOkAsync(
            HttpMethod.Delete, $"/api/users/{userId}/two-factor", new { password = host.AdminPassword }, await host.AdminTokenAsync());

        Assert.Null(await host.LastStepAsync(userId));
    }

    [Fact]
    public async Task ExistingUserWithoutALastStep_KeepsSigningIn_AndOtherUpdatesKeepTheStep()
    {
        var (userId, token, sharedKey) = await host.CreateUserWithTwoFactorAsync();
        await host.QueryAsync(context => context.Users.Where(user => user.Id == userId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(user => user.TwoFactorLastStep, (long?)null)));

        Assert.Equal(HttpStatusCode.OK, await SignInAsync(host.NextCode(sharedKey)));
        var step = await host.LastStepAsync(userId);
        Assert.Equal(host.Clock.GetUtcNow().ToUnixTimeSeconds() / 30, step);

        await host.QueryAsync(async context =>
        {
            var user = await context.Users.SingleAsync(item => item.Id == userId);
            user.FullName = "Renamed";
            user.TwoFactorLastStep = null;

            return await context.SaveChangesAsync();
        });
        Assert.Equal(step, await host.LastStepAsync(userId));
        Assert.NotEmpty(token);
    }
}
