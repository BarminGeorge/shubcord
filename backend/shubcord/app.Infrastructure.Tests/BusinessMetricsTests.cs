using System.Diagnostics.Metrics;
using app.Domain.Events;
using app.Infrastructure.Observability;

namespace app.Infrastructure.Tests;

[TestFixture]
public class BusinessMetricsTests
{
    [Test]
    public void Record_MessageCreated_EmitsEventAndMessageLength()
    {
        var measurements = new List<(string Instrument, long Value, Dictionary<string, object?> Tags)>();
        using var listener = CreateListener(measurements);

        var message = new MessageCreated(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "hello",
            DateTimeOffset.UtcNow,
            null,
            null,
            1);

        BusinessMetrics.Record(message);

        Assert.That(measurements.Any(measurement =>
            measurement.Instrument == "shubcord.business.events" &&
            measurement.Value == 1 &&
            Equals(measurement.Tags["event"], "message.created")), Is.True);
        Assert.That(measurements.Any(measurement =>
            measurement.Instrument == "shubcord.business.message.length" &&
            measurement.Value == "hello".Length), Is.True);
    }

    [Test]
    public void Record_ServerCreated_EmitsServerEvent()
    {
        var measurements = new List<(string Instrument, long Value, Dictionary<string, object?> Tags)>();
        using var listener = CreateListener(measurements);

        BusinessMetrics.Record(new ServerCreated(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "server",
            DateTimeOffset.UtcNow));

        Assert.That(measurements.Any(measurement =>
            measurement.Instrument == "shubcord.business.events" &&
            measurement.Value == 1 &&
            Equals(measurement.Tags["event"], "server.created")), Is.True);
    }

    private static MeterListener CreateListener(
        List<(string Instrument, long Value, Dictionary<string, object?> Tags)> measurements)
    {
        var listener = new MeterListener
        {
            InstrumentPublished = (instrument, meterListener) =>
            {
                if (instrument.Meter.Name == BusinessMetrics.MeterName)
                    meterListener.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
        {
            var tagValues = new Dictionary<string, object?>();
            foreach (var tag in tags)
                tagValues[tag.Key] = tag.Value;

            measurements.Add((instrument.Name, value, tagValues));
        });
        listener.Start();
        return listener;
    }
}
