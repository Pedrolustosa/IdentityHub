namespace IdentityHub.Infrastructure.Email;

public sealed class EmailDeliveryPolicy
{
    public static readonly IReadOnlyList<TimeSpan> DefaultRetryDelays =
        [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30)];

    public IReadOnlyList<TimeSpan> RetryDelays { get; init; } = DefaultRetryDelays;

    public TimeSpan DrainTimeout { get; init; } = TimeSpan.FromSeconds(10);

    public int Workers { get; init; } = 4;

    public Func<TimeSpan, CancellationToken, Task> Delay { get; init; } = Task.Delay;
}
