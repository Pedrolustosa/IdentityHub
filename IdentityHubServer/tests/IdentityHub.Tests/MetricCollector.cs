using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using IdentityHub.Infrastructure.Telemetry;
using Microsoft.Extensions.DependencyInjection;

namespace IdentityHub.Tests;

public sealed record CollectedMeasurement(string Instrument, double Value, IReadOnlyDictionary<string, object?> Tags)
{
    public string? Tag(string key) => Tags.TryGetValue(key, out var value) ? value?.ToString() : null;
}

public sealed class MetricCollector : IDisposable
{
    private readonly ServiceProvider? provider;
    private readonly MeterListener listener = new();
    private readonly ConcurrentQueue<CollectedMeasurement> measurements = new();
    private IdentityHubMetrics? metrics;

    public MetricCollector()
        : this(null)
    {
    }

    public MetricCollector(IMeterFactory? factory)
    {
        if (factory is null)
        {
            provider = new ServiceCollection().AddMetrics().BuildServiceProvider();
            factory = provider.GetRequiredService<IMeterFactory>();
        }

        Factory = factory;

        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            if (ReferenceEquals(instrument.Meter.Scope, Factory))
            {
                meterListener.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) => Add(instrument, value, tags));
        listener.SetMeasurementEventCallback<double>((instrument, value, tags, _) => Add(instrument, value, tags));
        listener.Start();
    }

    public IMeterFactory Factory { get; }

    public IdentityHubMetrics Metrics => metrics ??= new IdentityHubMetrics(Factory);

    public IReadOnlyList<CollectedMeasurement> All => measurements.ToList();

    public IReadOnlyList<CollectedMeasurement> Of(string instrument) =>
        measurements.Where(item => item.Instrument == instrument).ToList();

    public CollectedMeasurement Single(string instrument) => Assert.Single(Of(instrument));

    public void ObserveGauges() => listener.RecordObservableInstruments();

    public void Dispose()
    {
        listener.Dispose();
        provider?.Dispose();
    }

    private void Add(Instrument instrument, double value, ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        var copy = new Dictionary<string, object?>(StringComparer.Ordinal);

        foreach (var tag in tags)
        {
            copy[tag.Key] = tag.Value;
        }

        measurements.Enqueue(new CollectedMeasurement(instrument.Name, value, copy));
    }
}

public static class TestMetrics
{
    private static readonly ServiceProvider Provider = new ServiceCollection().AddMetrics().BuildServiceProvider();

    public static IdentityHubMetrics None { get; } = new(Provider.GetRequiredService<IMeterFactory>());
}
