using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;

namespace IdentityHub.Application.Abstractions;

public interface IAuditedTransaction
{
    Task<Result> ExecuteAsync(
        Func<CancellationToken, Task<Result>> operation, Func<AuditEntry> entry, CancellationToken cancellationToken);

    Task<Result<T>> ExecuteAsync<T>(
        Func<CancellationToken, Task<Result<T>>> operation, Func<T, AuditEntry> entry, CancellationToken cancellationToken);

    Task<Result<T>> ExecuteWithEntriesAsync<T>(
        Func<CancellationToken, Task<Result<T>>> operation,
        Func<T, IReadOnlyList<AuditEntry>> entries,
        CancellationToken cancellationToken);
}
