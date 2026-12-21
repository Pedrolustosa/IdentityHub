using System.Diagnostics;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Telemetry;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace IdentityHub.Infrastructure.Audit;

public class AuditedTransaction(
    AppDbContext context,
    AuditChainLock chainLock,
    AuditLogWriter writer,
    AuditFailureReporter failures,
    IOperationsMetrics metrics)
    : IAuditedTransaction
{
    private const string UnavailableMessage = "The audit event could not be recorded, so the operation was not performed.";

    public Task<Result> ExecuteAsync(
        Func<CancellationToken, Task<Result>> operation, Func<AuditEntry> entry, CancellationToken cancellationToken)
    {
        return RunAsync(
            operation,
            _ => [entry()],
            () => Result.Failure(ErrorKind.Unavailable, UnavailableMessage, ErrorCodes.AuditUnavailable),
            cancellationToken);
    }

    public Task<Result<T>> ExecuteAsync<T>(
        Func<CancellationToken, Task<Result<T>>> operation, Func<T, AuditEntry> entry, CancellationToken cancellationToken)
    {
        return RunAsync(
            operation,
            result => [entry(result.Value!)],
            () => Result<T>.Failure(ErrorKind.Unavailable, UnavailableMessage, ErrorCodes.AuditUnavailable),
            cancellationToken);
    }

    public Task<Result<T>> ExecuteWithEntriesAsync<T>(
        Func<CancellationToken, Task<Result<T>>> operation,
        Func<T, IReadOnlyList<AuditEntry>> entries,
        CancellationToken cancellationToken)
    {
        return RunAsync(
            operation,
            result => entries(result.Value!),
            () => Result<T>.Failure(ErrorKind.Unavailable, UnavailableMessage, ErrorCodes.AuditUnavailable),
            cancellationToken);
    }

    private async Task<TResult> RunAsync<TResult>(
        Func<CancellationToken, Task<TResult>> operation,
        Func<TResult, IReadOnlyList<AuditEntry>> entry,
        Func<TResult> unavailable,
        CancellationToken cancellationToken)
        where TResult : Result
    {
        using var activity = IdentityHubTelemetry.StartActivity(SpanNames.AuditWrite);
        var started = Stopwatch.GetTimestamp();

        try
        {
            var result = await RunLockedAsync(operation, entry, unavailable, cancellationToken);

            metrics.AuditWriteCompleted(Stopwatch.GetElapsedTime(started));
            activity.SetResult(result);

            return result;
        }
        catch (Exception exception) when (activity.RecordFailure(exception))
        {
            throw;
        }
    }

    private async Task<TResult> RunLockedAsync<TResult>(
        Func<CancellationToken, Task<TResult>> operation,
        Func<TResult, IReadOnlyList<AuditEntry>> entry,
        Func<TResult> unavailable,
        CancellationToken cancellationToken)
        where TResult : Result
    {
        IDisposable held;

        try
        {
            held = await chainLock.AcquireAsync(cancellationToken);
        }
        catch (TimeoutException exception)
        {
            failures.Report(AuditFailureReporter.UnknownEvent, exception);

            return unavailable();
        }

        using (held)
        {
            return await context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
                TResult result;

                try
                {
                    result = await operation(cancellationToken);
                }
                catch (Exception)
                {
                    await RollbackAsync(transaction);

                    throw;
                }

                if (!result.IsSuccess)
                {
                    await RollbackAsync(transaction);

                    return result;
                }

                return await TrySealAsync(() => entry(result), transaction) ? result : unavailable();
            });
        }
    }

    private async Task<bool> TrySealAsync(Func<IReadOnlyList<AuditEntry>> entries, IDbContextTransaction transaction)
    {
        var eventName = AuditFailureReporter.UnknownEvent;

        try
        {
            foreach (var value in entries())
            {
                eventName = value.Action.ToString();

                await writer.AppendAsync(value, CancellationToken.None);
            }

            await context.SaveChangesAsync(CancellationToken.None);
            await transaction.CommitAsync(CancellationToken.None);

            return true;
        }
        catch (Exception exception)
        {
            failures.Report(eventName, exception);
            await RollbackAsync(transaction);

            return false;
        }
    }

    private async Task RollbackAsync(IDbContextTransaction transaction)
    {
        context.ChangeTracker.Clear();

        try
        {
            await transaction.RollbackAsync(CancellationToken.None);
        }
        catch (Exception)
        {
            await transaction.DisposeAsync();
        }
    }
}
