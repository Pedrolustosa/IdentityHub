using System.Text;
using IdentityHub.Domain.Entities;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Audit;

namespace IdentityHub.Tests;

public class AuditHasherTests
{
    private const string KnownHash = "5353c836515db9308f801a473f9219804297bcefced328e7a1913e39ae39fb3e";
    private static readonly byte[] Key = Encoding.UTF8.GetBytes("fictitious-integrity-key-for-tests-0001");

    private static AuditLog Log() => new()
    {
        Id = Guid.Parse("11111111-2222-3333-4444-555555555555"),
        OccurredAt = new DateTime(2026, 12, 1, 12, 30, 45, DateTimeKind.Utc).AddTicks(1234567),
        Action = AuditAction.RoleAssigned,
        ActorUserId = "u-1",
        ActorEmail = "actor@example.test",
        TargetUserId = "u-2",
        IpAddress = "203.0.113.10",
        UserAgent = "agent",
        Details = "line 1\nline 2 \\ end",
        Succeeded = true,
        Sequence = 7,
        PreviousHash = AuditHasher.Genesis,
        HashKeyId = "k1",
        HashVersion = 1
    };

    public static TheoryData<string, Action<AuditLog>> Changes => new()
    {
        { nameof(AuditLog.Id), log => log.Id = Guid.Empty },
        { nameof(AuditLog.OccurredAt), log => log.OccurredAt = log.OccurredAt.AddTicks(1) },
        { nameof(AuditLog.Action), log => log.Action = AuditAction.RoleRemoved },
        { nameof(AuditLog.ActorUserId), log => log.ActorUserId = "u-3" },
        { nameof(AuditLog.ActorEmail), log => log.ActorEmail = "other@example.test" },
        { nameof(AuditLog.TargetUserId), log => log.TargetUserId = null },
        { nameof(AuditLog.TargetEmail), log => log.TargetEmail = "target@example.test" },
        { nameof(AuditLog.IpAddress), log => log.IpAddress = "203.0.113.11" },
        { nameof(AuditLog.UserAgent), log => log.UserAgent = "browser" },
        { nameof(AuditLog.Details), log => log.Details = "Admin" },
        { nameof(AuditLog.Succeeded), log => log.Succeeded = false },
        { nameof(AuditLog.Sequence), log => log.Sequence = 8 },
        { nameof(AuditLog.PreviousHash), log => log.PreviousHash = "abc" },
        { nameof(AuditLog.HashKeyId), log => log.HashKeyId = "k2" },
        { nameof(AuditLog.HashVersion), log => log.HashVersion = 2 }
    };

    [Fact]
    public void Compute_KnownVector_MatchesTheIndependentHmac()
    {
        Assert.Equal(KnownHash, AuditHasher.Compute(Log(), Key));
    }

    [Fact]
    public void Compute_SameValuesReadBackFromTheDatabase_GivesTheSameHash()
    {
        var stored = Log();
        stored.OccurredAt = DateTime.SpecifyKind(stored.OccurredAt, DateTimeKind.Unspecified);

        Assert.Equal(AuditHasher.Compute(Log(), Key), AuditHasher.Compute(stored, Key));
    }

    [Theory]
    [MemberData(nameof(Changes))]
    public void Compute_AnyFieldChanged_GivesAnotherHash(string field, Action<AuditLog> change)
    {
        var changed = Log();
        change(changed);

        Assert.True(KnownHash != AuditHasher.Compute(changed, Key), field);
    }

    [Fact]
    public void Changes_CoverEveryFieldExceptTheHash()
    {
        var fields = typeof(AuditLog).GetProperties().Select(property => property.Name).Where(name => name != nameof(AuditLog.Hash));

        Assert.Equal(fields.Order(), Changes.Select(row => (string)row[0]).Order());
    }

    [Fact]
    public void Compute_DifferentKey_GivesAnotherHash()
    {
        Assert.NotEqual(KnownHash, AuditHasher.Compute(Log(), Encoding.UTF8.GetBytes("another-fictitious-key-for-tests-00002")));
    }

    [Fact]
    public void Compute_ValueThatImitatesAnotherField_GivesAnotherHash()
    {
        var first = Log();
        first.UserAgent = "agent\nDetails=User";
        first.Details = null;
        var second = Log();
        second.UserAgent = "agent";
        second.Details = "User\nDetails=";

        Assert.NotEqual(AuditHasher.Compute(first, Key), AuditHasher.Compute(second, Key));
    }
}
