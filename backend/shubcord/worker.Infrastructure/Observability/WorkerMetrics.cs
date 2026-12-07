using System.Diagnostics.Metrics;
using app.Application.Contracts.Events;

namespace worker.Infrastructure.Observability;

public static class WorkerMetrics
{
    public const string MeterName = "Shubcord.Worker";

    private static readonly Meter Meter = new(MeterName);

    private static readonly Counter<long> Events = Meter.CreateCounter<long>(
        "shubcord.worker.events",
        unit: "{event}",
        description: "Integration events projected by the worker.");

    private static readonly Counter<long> Failures = Meter.CreateCounter<long>(
        "shubcord.worker.failures",
        unit: "{event}",
        description: "Integration events that failed after all retries.");

    private static readonly Histogram<double> Duration = Meter.CreateHistogram<double>(
        "shubcord.worker.duration",
        unit: "s",
        description: "Time the worker spends projecting an integration event.");

    private static readonly Histogram<double> ProjectionLag = Meter.CreateHistogram<double>(
        "shubcord.worker.projection.lag",
        unit: "s",
        description: "Delay between event occurrence and read-model projection.");

    public static void Projected(IntegrationEvent message, TimeSpan duration)
    {
        var eventName = message.GetType().Name;
        var tag = new KeyValuePair<string, object?>("event", eventName);

        Events.Add(1, tag);
        Duration.Record(duration.TotalSeconds, tag);
        ProjectionLag.Record(
            Math.Max(0, (DateTimeOffset.UtcNow - message.OccurredAt).TotalSeconds), tag);
    }

    public static void Failed(string eventName) =>
        Failures.Add(1, new KeyValuePair<string, object?>("event", eventName));
}
