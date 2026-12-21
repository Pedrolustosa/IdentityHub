using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Responses;
using IdentityHub.Application.Telemetry;
using IdentityHub.Domain.Entities;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IdentityHub.Infrastructure.Audit;

public class AuditIntegrityVerifier(
    AppDbContext context,
    AuditKeyProvider keys,
    AuditHealth health,
    IOperationsMetrics metrics,
    ILogger<AuditIntegrityVerifier> logger)
    : IAuditIntegrityVerifier
{
    public const int BatchSize = 1000;

    public async Task<AuditVerificationResponse> VerifyAsync(CancellationToken cancellationToken)
    {
        using var activity = IdentityHubTelemetry.StartActivity(SpanNames.AuditVerify);

        try
        {
            var verification = await VerifyChainAsync(cancellationToken);
            health.RecordVerification(verification);
            activity?.SetTag(SpanNames.AuditCheckedCountTag, verification.Checked);

            if (!verification.Verified)
            {
                logger.LogError(
                    "AUDIT_INTEGRITY_BROKEN sequence={FirstBrokenSequence} reason={Reason}",
                    verification.FirstBrokenSequence, verification.Reason);
                metrics.AuditIntegrityBroken();
                activity.SetError(verification.Reason);
            }
            else
            {
                activity.SetOk();
            }

            return verification;
        }
        catch (Exception exception) when (activity.RecordFailure(exception))
        {
            throw;
        }
    }

    private async Task<AuditVerificationResponse> VerifyChainAsync(CancellationToken cancellationToken)
    {
        var expected = 1L;
        var previousHash = AuditHasher.Genesis;

        while (true)
        {
            var (batch, unreadable) = await LoadBatchAsync(expected, cancellationToken);

            foreach (var log in batch)
            {
                if (FindProblem(log, expected, previousHash) is { } reason)
                {
                    return Broken(expected, reason);
                }

                previousHash = log.Hash!;
                expected++;
            }

            if (unreadable)
            {
                return Broken(expected, AuditIntegrityReasons.HashMismatch);
            }

            if (batch.Count < BatchSize)
            {
                break;
            }
        }

        return await HasRecordsOutsideTheChainAsync(cancellationToken)
            ? Broken(expected, AuditIntegrityReasons.SequenceGap)
            : new AuditVerificationResponse(true, expected - 1, null, null);
    }

    private string? FindProblem(AuditLog log, long expected, string previousHash)
    {
        if (log.Sequence != expected)
        {
            return AuditIntegrityReasons.SequenceGap;
        }

        if (keys.Find(log.HashKeyId) is not { } key)
        {
            return AuditIntegrityReasons.UnknownKey;
        }

        if (log.PreviousHash != previousHash)
        {
            return AuditIntegrityReasons.PreviousHashMismatch;
        }

        return log.HashVersion == AuditHasher.CurrentVersion && log.Hash == AuditHasher.Compute(log, key)
            ? null
            : AuditIntegrityReasons.HashMismatch;
    }

    private async Task<(IReadOnlyList<AuditLog> Batch, bool Unreadable)> LoadBatchAsync(
        long from, CancellationToken cancellationToken)
    {
        var batch = new List<AuditLog>();
        var query = context.AuditLogs
            .AsNoTracking()
            .Where(log => log.Sequence >= from)
            .OrderBy(log => log.Sequence)
            .Take(BatchSize);

        try
        {
            await foreach (var log in query.AsAsyncEnumerable().WithCancellation(cancellationToken))
            {
                batch.Add(log);
            }
        }
        catch (Exception exception) when (exception
            is FormatException or InvalidCastException or InvalidOperationException or ArgumentException)
        {
            return (batch, true);
        }

        return (batch, false);
    }

    private Task<bool> HasRecordsOutsideTheChainAsync(CancellationToken cancellationToken) =>
        context.AuditLogs.AnyAsync(log => log.Sequence == null || log.Sequence < 1, cancellationToken);

    private static AuditVerificationResponse Broken(long sequence, string reason) => new(false, sequence - 1, sequence, reason);
}
