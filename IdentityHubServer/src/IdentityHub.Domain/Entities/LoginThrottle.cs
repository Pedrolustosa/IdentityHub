namespace IdentityHub.Domain.Entities;

public class LoginThrottle
{
    public const int KeyHashLength = 64;

    public Guid Id { get; set; }
    public string KeyHash { get; set; } = string.Empty;
    public int Failures { get; set; }
    public DateTime WindowStartedAt { get; set; }
    public int Escalation { get; set; }
    public DateTime? LockedUntil { get; set; }
    public DateTime UpdatedAt { get; set; }
}
