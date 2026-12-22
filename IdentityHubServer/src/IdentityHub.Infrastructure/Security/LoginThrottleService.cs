using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Options;
using IdentityHub.Application.Telemetry;
using IdentityHub.Domain.Entities;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace IdentityHub.Infrastructure.Security;

public sealed class LoginThrottleService(
    AppDbContext context,
    LoginThrottleKey key,
    IClientOrigin origin,
    IOptions<LoginThrottleOptions> options,
    TimeProvider timeProvider,
    IAuthMetrics metrics) : ILoginThrottle
{
    public async Task<TimeSpan?> GetBlockAsync(LoginThrottleSubject subject, CancellationToken cancellationToken = default)
    {
        var hash = HashOf(subject);
        var now = Now();
        var lockedUntil = await context.LoginThrottles
            .AsNoTracking()
            .Where(throttle => throttle.KeyHash == hash && throttle.LockedUntil > now)
            .Select(throttle => throttle.LockedUntil)
            .FirstOrDefaultAsync(cancellationToken);

        return lockedUntil is { } until ? until - now : null;
    }

    public async Task<LoginThrottleFailure> RecordFailureAsync(
        LoginThrottleSubject subject, CancellationToken cancellationToken = default)
    {
        var settings = options.Value;
        var hash = HashOf(subject);
        var now = Now();
        var windowCutoff = now - settings.Window;
        var resetCutoff = now - settings.ResetAfter;
        var id = Guid.NewGuid();

        var state = (await context.Database.SqlQuery<ThrottleState>($"""
            INSERT INTO "LoginThrottles" ("Id", "KeyHash", "Failures", "WindowStartedAt", "Escalation", "LockedUntil", "UpdatedAt")
            VALUES ({id}, {hash}, 1, {now}, 0, NULL, {now})
            ON CONFLICT ("KeyHash") DO UPDATE SET
                "Escalation" = CASE
                    WHEN (CASE WHEN "LockedUntil" IS NOT NULL AND "LockedUntil" > "UpdatedAt" THEN "LockedUntil" ELSE "UpdatedAt" END) <= {resetCutoff}
                    THEN 0 ELSE "Escalation" END,
                "Failures" = CASE WHEN "WindowStartedAt" <= {windowCutoff} THEN 1 ELSE "Failures" + 1 END,
                "WindowStartedAt" = CASE WHEN "WindowStartedAt" <= {windowCutoff} THEN {now} ELSE "WindowStartedAt" END,
                "UpdatedAt" = {now}
            RETURNING "Failures", "Escalation"
            """).ToListAsync(cancellationToken)).Single();

        if (state.Failures < settings.MaxFailures)
        {
            return new LoginThrottleFailure(false, null);
        }

        var duration = settings.LockDurationFor(state.Escalation);
        var until = now + duration;
        var locked = await context.Database.ExecuteSqlAsync($"""
            UPDATE "LoginThrottles"
            SET "LockedUntil" = {until}, "Escalation" = "Escalation" + 1, "Failures" = 0,
                "WindowStartedAt" = {now}, "UpdatedAt" = {now}
            WHERE "KeyHash" = {hash} AND "Failures" >= {settings.MaxFailures}
                AND ("LockedUntil" IS NULL OR "LockedUntil" <= {now})
            """, cancellationToken);

        if (locked == 0)
        {
            return new LoginThrottleFailure(false, null);
        }

        metrics.AccountLocked();

        return new LoginThrottleFailure(true, duration);
    }

    public Task RecordSuccessAsync(LoginThrottleSubject subject, CancellationToken cancellationToken = default)
    {
        var hash = HashOf(subject);

        return context.LoginThrottles.Where(throttle => throttle.KeyHash == hash).ExecuteDeleteAsync(cancellationToken);
    }

    public Task<int> DeleteStaleAsync(CancellationToken cancellationToken = default)
    {
        var settings = options.Value;
        var now = Now();
        var windowCutoff = now - settings.Window;
        var resetCutoff = now - settings.ResetAfter;

        return context.LoginThrottles
            .Where(throttle =>
                (throttle.LockedUntil == null && throttle.Escalation == 0 && throttle.UpdatedAt < windowCutoff)
                || (throttle.UpdatedAt < resetCutoff && (throttle.LockedUntil == null || throttle.LockedUntil < resetCutoff)))
            .ExecuteDeleteAsync(cancellationToken);
    }

    private string HashOf(LoginThrottleSubject subject) => key.Hash($"{subject.Value}\n{origin.PartitionKey}");

    private DateTime Now() => timeProvider.GetUtcNow().UtcDateTime;

    public sealed class ThrottleState
    {
        public int Failures { get; set; }
        public int Escalation { get; set; }
    }
}
