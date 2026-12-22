using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Enums;
using Moq;

namespace IdentityHub.Tests;

public class AuditServiceExtensionsTests
{
    private static readonly AuditEntry Entry =
        new(AuditAction.AvatarRemoved, "user-1", null, "user-1", null, null, null, null, true);

    [Fact]
    public async Task TryRecord_WhenTheWriterFails_KeepsGoing()
    {
        var audit = new Mock<IAuditService>();
        audit.Setup(service => service.RecordAsync(Entry, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("database is gone"));

        await audit.Object.TryRecordAsync(Entry, CancellationToken.None);

        audit.Verify(service => service.RecordAsync(Entry, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task TryRecord_CancellationWithoutARequestToCancel_KeepsGoing()
    {
        var audit = new Mock<IAuditService>();
        audit.Setup(service => service.RecordAsync(Entry, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OperationCanceledException());

        await audit.Object.TryRecordAsync(Entry, CancellationToken.None);

        audit.Verify(service => service.RecordAsync(Entry, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task TryRecord_WhenTheCallerCancelled_PropagatesTheCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var audit = new Mock<IAuditService>();
        audit.Setup(service => service.RecordAsync(Entry, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OperationCanceledException(cancellation.Token));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => audit.Object.TryRecordAsync(Entry, cancellation.Token));
    }
}
