namespace IdentityHub.Application.Abstractions;

public interface ILoginThrottle
{
    Task<TimeSpan?> GetBlockAsync(LoginThrottleSubject subject, CancellationToken cancellationToken = default);

    Task<LoginThrottleFailure> RecordFailureAsync(
        LoginThrottleSubject subject, CancellationToken cancellationToken = default);

    Task<int?> CountAsync(LoginThrottleSubject subject, bool increment, CancellationToken cancellationToken = default);

    Task RecordSuccessAsync(LoginThrottleSubject subject, CancellationToken cancellationToken = default);

    Task<int> DeleteStaleAsync(CancellationToken cancellationToken = default);
}

public readonly record struct LoginThrottleSubject
{
    private LoginThrottleSubject(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public static LoginThrottleSubject ForIdentifier(string? identifier) =>
        new($"identifier:{(identifier ?? string.Empty).Trim().ToUpperInvariant()}");

    public static LoginThrottleSubject ForUser(string userId) => new($"user:{userId}");

    public static LoginThrottleSubject UnknownAccountFailures { get; } = new("origin:unknown-account-failures");
}

public readonly record struct LoginThrottleFailure(bool BlockedNow, TimeSpan? BlockedFor);
