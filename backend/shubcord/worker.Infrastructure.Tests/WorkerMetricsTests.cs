using System.Diagnostics.Metrics;
using app.Application.Contracts.Events;
using NUnit.Framework;
using worker.Infrastructure.Observability;

namespace worker.Infrastructure.Tests;

[TestFixture]
public class WorkerMetricsTests
{
    [Test]
    public void Projected_RecordsEventDurationAndLag()
    {
        var counters = new List<(string Instrument, long Value, Dictionary<string, object?> Tags)>();
        var histograms = new List<(string Instrument, double Value, Dictionary<string, object?> Tags)>();
        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, meterListener) =>
            {
                if (instrument.Meter.Name == WorkerMetrics.MeterName)
                    meterListener.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
            counters.Add((instrument.Name, value, CopyTags(tags))));
        listener.SetMeasurementEventCallback<double>((instrument, value, tags, _) =>
            histograms.Add((instrument.Name, value, CopyTags(tags))));
        listener.Start();

        var message = new MessageCreated(
            Guid.NewGuid(),
            1,
            DateTimeOffset.UtcNow.AddSeconds(-1),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "hello",
            DateTimeOffset.UtcNow.AddSeconds(-1),
            null,
            null,
            1);

        WorkerMetrics.Projected(message, TimeSpan.FromMilliseconds(25));

        Assert.That(counters.Any(measurement =>
            measurement.Instrument == "shubcord.worker.events" &&
            measurement.Value == 1 &&
            Equals(measurement.Tags["event"], nameof(MessageCreated))), Is.True);
        Assert.That(histograms.Any(measurement =>
            measurement.Instrument == "shubcord.worker.duration" &&
            measurement.Value == 0.025 &&
            Equals(measurement.Tags["event"], nameof(MessageCreated))), Is.True);
        Assert.That(histograms.Any(measurement =>
            measurement.Instrument == "shubcord.worker.projection.lag" &&
            measurement.Value >= 0 &&
            Equals(measurement.Tags["event"], nameof(MessageCreated))), Is.True);
    }

    [Test]
    public void Failed_RecordsFailureForEvent()
    {
        var counters = new List<(string Instrument, long Value, Dictionary<string, object?> Tags)>();
        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, meterListener) =>
            {
                if (instrument.Meter.Name == WorkerMetrics.MeterName)
                    meterListener.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
            counters.Add((instrument.Name, value, CopyTags(tags))));
        listener.Start();

        WorkerMetrics.Failed(nameof(MessageCreated));

        Assert.That(counters.Any(measurement =>
            measurement.Instrument == "shubcord.worker.failures" &&
            measurement.Value == 1 &&
            Equals(measurement.Tags["event"], nameof(MessageCreated))), Is.True);
    }

    private static Dictionary<string, object?> CopyTags(ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        var values = new Dictionary<string, object?>();
        foreach (var tag in tags)
            values[tag.Key] = tag.Value;
        return values;
    }
}
