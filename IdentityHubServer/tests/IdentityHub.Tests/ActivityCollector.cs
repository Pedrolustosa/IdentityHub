using System.Collections.Concurrent;
using System.Diagnostics;
using IdentityHub.Application.Telemetry;

namespace IdentityHub.Tests;

public sealed class ActivityCollector : IDisposable
{
    private readonly ActivityListener listener;
    private readonly ConcurrentQueue<Activity> stopped = new();
    private readonly Activity root;

    public ActivityCollector(params string[] sources)
    {
        var names = sources.Length == 0 ? [IdentityHubTelemetry.Name] : sources;

        root = new Activity("identityhub.test");
        root.SetIdFormat(ActivityIdFormat.W3C);
        TraceId = ActivityTraceId.CreateRandom();
        root.SetParentId(TraceId, ActivitySpanId.CreateRandom(), ActivityTraceFlags.Recorded);

        listener = new ActivityListener
        {
            ShouldListenTo = source => names.Contains(source.Name),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity =>
            {
                if (activity.TraceId == TraceId)
                {
                    stopped.Enqueue(activity);
                }
            }
        };
        ActivitySource.AddActivityListener(listener);
        root.Start();
    }

    public ActivityTraceId TraceId { get; }

    public string TraceParent => $"00-{TraceId}-{ActivitySpanId.CreateRandom()}-01";

    public IReadOnlyList<Activity> Spans => stopped.Where(activity => activity.Source.Name == IdentityHubTelemetry.Name).ToList();

    public IReadOnlyList<Activity> All => stopped.ToList();

    public Activity Single(string name) => Assert.Single(Spans, activity => activity.OperationName == name);

    public void Dispose()
    {
        root.Stop();
        listener.Dispose();
    }
}
