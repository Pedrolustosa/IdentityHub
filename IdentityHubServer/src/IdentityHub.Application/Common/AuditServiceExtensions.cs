using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;

namespace IdentityHub.Application.Common;

public static class AuditServiceExtensions
{
    public static async Task TryRecordAsync(this IAuditService audit, AuditEntry entry, CancellationToken cancellationToken)
    {
        try
        {
            await audit.RecordAsync(entry, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
        }
    }

    public static string FailureDetails(this Result result, string? prefix = null)
    {
        var reason = result.Code ?? result.Kind?.ToString() ?? "error";
        return prefix is null ? reason : $"{prefix}: {reason}";
    }
}
