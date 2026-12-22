using System.Linq.Expressions;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Options;
using IdentityHub.Application.Telemetry;
using IdentityHub.Domain.Entities;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IdentityHub.Infrastructure.Security;

public sealed class LoginThrottleService(
    AppDbContext context,
    LoginThrottleKey key,
    IClientOrigin origin,
    IOptions<LoginThrottleOptions> options,
    TimeProvider timeProvider,
    IAuthMetrics metrics,
    LoginThrottleMaintenance maintenance,
    ILogger<LoginThrottleService> logger) : ILoginThrottle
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

        var state = await WithCapacityAsync(
            () => UpsertFailureAsync(hash, now, settings, cancellationToken), now, settings, cancellationToken);

        if (state is null || state.Failures < settings.MaxFailures)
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

    public async Task<int?> CountAsync(
        LoginThrottleSubject subject, bool increment, CancellationToken cancellationToken = default)
    {
        var settings = options.Value;
        var hash = HashOf(subject);
        var now = Now();
        var amount = increment ? 1 : 0;

        var state = await WithCapacityAsync(
            () => UpsertCountAsync(hash, amount, now, settings, cancellationToken), now, settings, cancellationToken);

        return state?.Failures;
    }

    public Task RecordSuccessAsync(LoginThrottleSubject subject, CancellationToken cancellationToken = default)
    {
        var hash = HashOf(subject);

        return context.LoginThrottles.Where(throttle => throttle.KeyHash == hash).ExecuteDeleteAsync(cancellationToken);
    }

    public Task<int> DeleteStaleAsync(CancellationToken cancellationToken = default) =>
        context.LoginThrottles.Where(IsStale(Now(), options.Value)).ExecuteDeleteAsync(cancellationToken);

    private static Expression<Func<LoginThrottle, bool>> IsStale(DateTime now, LoginThrottleOptions settings)
    {
        var windowCutoff = now - settings.Window;
        var resetCutoff = now - settings.ResetAfter;

        return throttle =>
            (throttle.LockedUntil == null && throttle.Escalation == 0 && throttle.UpdatedAt < windowCutoff)
            || (throttle.UpdatedAt < resetCutoff && (throttle.LockedUntil == null || throttle.LockedUntil < resetCutoff));
    }

    private async Task<ThrottleState?> WithCapacityAsync(
        Func<Task<ThrottleState?>> upsert, DateTime now, LoginThrottleOptions settings, CancellationToken cancellationToken)
    {
        if (maintenance.TryStartPrune(now))
        {
            await PruneAsync(now, settings, cancellationToken);
        }

        var state = await upsert();

        if (state is not null)
        {
            return state;
        }

        await PruneAsync(now, settings, cancellationToken);
        await EvictOldestUnlockedAsync(now, cancellationToken);
        state = await upsert();

        if (state is null && maintenance.TryClaimCapacityWarning(now, settings.Window))
        {
            logger.LogWarning("LOGIN_THROTTLE_CAPACITY_REACHED maxEntries={MaxEntries}", settings.MaxEntries);
        }

        return state;
    }

    private Task<int> PruneAsync(DateTime now, LoginThrottleOptions settings, CancellationToken cancellationToken)
    {
        var batch = context.LoginThrottles
            .Where(IsStale(now, settings))
            .OrderBy(throttle => throttle.UpdatedAt)
            .Take(LoginThrottleMaintenance.PruneBatchSize)
            .Select(throttle => throttle.Id);

        return context.LoginThrottles.Where(throttle => batch.Contains(throttle.Id)).ExecuteDeleteAsync(cancellationToken);
    }

    private Task<int> EvictOldestUnlockedAsync(DateTime now, CancellationToken cancellationToken)
    {
        var oldest = context.LoginThrottles
            .Where(throttle => throttle.LockedUntil == null || throttle.LockedUntil <= now)
            .OrderBy(throttle => throttle.UpdatedAt)
            .Take(1)
            .Select(throttle => throttle.Id);

        return context.LoginThrottles.Where(throttle => oldest.Contains(throttle.Id)).ExecuteDeleteAsync(cancellationToken);
    }

    private async Task<ThrottleState?> UpsertFailureAsync(
        string hash, DateTime now, LoginThrottleOptions settings, CancellationToken cancellationToken)
    {
        var windowCutoff = now - settings.Window;
        var resetCutoff = now - settings.ResetAfter;
        var id = Guid.NewGuid();

        return (await context.Database.SqlQuery<ThrottleState>($"""
            INSERT INTO "LoginThrottles" ("Id", "KeyHash", "Failures", "WindowStartedAt", "Escalation", "LockedUntil", "UpdatedAt")
            SELECT {id}, {hash}, 1, {now}, 0, NULL, {now}
            WHERE EXISTS (SELECT 1 FROM "LoginThrottles" WHERE "KeyHash" = {hash})
                OR (SELECT COUNT(*) FROM "LoginThrottles") < {settings.MaxEntries}
            ON CONFLICT ("KeyHash") DO UPDATE SET
                "Escalation" = CASE
                    WHEN (CASE WHEN "LockedUntil" IS NOT NULL AND "LockedUntil" > "UpdatedAt" THEN "LockedUntil" ELSE "UpdatedAt" END) <= {resetCutoff}
                    THEN 0 ELSE "Escalation" END,
                "Failures" = CASE WHEN "WindowStartedAt" <= {windowCutoff} THEN 1 ELSE "Failures" + 1 END,
                "WindowStartedAt" = CASE WHEN "WindowStartedAt" <= {windowCutoff} THEN {now} ELSE "WindowStartedAt" END,
                "UpdatedAt" = {now}
            RETURNING "Failures", "Escalation"
            """).ToListAsync(cancellationToken)).SingleOrDefault();
    }

    private async Task<ThrottleState?> UpsertCountAsync(
        string hash, int amount, DateTime now, LoginThrottleOptions settings, CancellationToken cancellationToken)
    {
        var windowCutoff = now - settings.Window;
        var id = Guid.NewGuid();

        return (await context.Database.SqlQuery<ThrottleState>($"""
            INSERT INTO "LoginThrottles" ("Id", "KeyHash", "Failures", "WindowStartedAt", "Escalation", "LockedUntil", "UpdatedAt")
            SELECT {id}, {hash}, {amount}, {now}, 0, NULL, {now}
            WHERE EXISTS (SELECT 1 FROM "LoginThrottles" WHERE "KeyHash" = {hash})
                OR (SELECT COUNT(*) FROM "LoginThrottles") < {settings.MaxEntries}
            ON CONFLICT ("KeyHash") DO UPDATE SET
                "Failures" = CASE WHEN "WindowStartedAt" <= {windowCutoff} THEN {amount} ELSE "Failures" + {amount} END,
                "WindowStartedAt" = CASE WHEN "WindowStartedAt" <= {windowCutoff} THEN {now} ELSE "WindowStartedAt" END,
                "UpdatedAt" = {now}
            RETURNING "Failures", "Escalation"
            """).ToListAsync(cancellationToken)).SingleOrDefault();
    }

    private string HashOf(LoginThrottleSubject subject) => key.Hash($"{subject.Value}\n{origin.PartitionKey}");

    private DateTime Now() => timeProvider.GetUtcNow().UtcDateTime;

    public sealed class ThrottleState
    {
        public int Failures { get; set; }
        public int Escalation { get; set; }
    }
}
