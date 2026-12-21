using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Tests;

internal sealed class FakeAuditedTransaction(IAuditService audit) : IAuditedTransaction
{
    public async Task<Result> ExecuteAsync(
        Func<CancellationToken, Task<Result>> operation, Func<AuditEntry> entry, CancellationToken cancellationToken)
    {
        var result = await operation(cancellationToken);

        if (result.IsSuccess)
        {
            await RecordAsync(entry(), cancellationToken);
        }

        return result;
    }

    public async Task<Result<T>> ExecuteAsync<T>(
        Func<CancellationToken, Task<Result<T>>> operation, Func<T, AuditEntry> entry, CancellationToken cancellationToken)
    {
        var result = await operation(cancellationToken);

        if (result.IsSuccess)
        {
            await RecordAsync(entry(result.Value!), cancellationToken);
        }

        return result;
    }

    public async Task<Result<T>> ExecuteWithEntriesAsync<T>(
        Func<CancellationToken, Task<Result<T>>> operation,
        Func<T, IReadOnlyList<AuditEntry>> entries,
        CancellationToken cancellationToken)
    {
        var result = await operation(cancellationToken);

        if (result.IsSuccess)
        {
            foreach (var entry in entries(result.Value!))
            {
                await RecordAsync(entry, cancellationToken);
            }
        }

        return result;
    }

    private Task RecordAsync(AuditEntry entry, CancellationToken cancellationToken)
    {
        Assert.True(entry.Succeeded);
        Assert.Equal(AuditCriticality.Critical, entry.Action.GetCriticality());

        return audit.RecordAsync(entry, cancellationToken);
    }
}
