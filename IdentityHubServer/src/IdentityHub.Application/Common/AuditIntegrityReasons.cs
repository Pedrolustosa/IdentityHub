namespace IdentityHub.Application.Common;

public static class AuditIntegrityReasons
{
    public const string HashMismatch = "hash_mismatch";
    public const string PreviousHashMismatch = "previous_hash_mismatch";
    public const string SequenceGap = "sequence_gap";
    public const string UnknownKey = "unknown_key";
}
