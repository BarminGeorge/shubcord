using System.Diagnostics;
using Serilog.Core;
using Serilog.Events;

namespace shubcord.Logging.Tests;

public sealed class ActivityLogEnricherTests
{
    [Test]
    [NonParallelizable]
    public void AddsTraceAndSpanIdsFromCurrentActivity()
    {
        using var activity = new Activity("request").Start();
        var logEvent = CreateLogEvent();

        new ActivityLogEnricher().Enrich(logEvent, new PropertyFactory());

        Assert.Multiple(() =>
        {
            Assert.That(((ScalarValue)logEvent.Properties["traceId"]).Value,
                Is.EqualTo(activity.TraceId.ToHexString()));
            Assert.That(((ScalarValue)logEvent.Properties["spanId"]).Value,
                Is.EqualTo(activity.SpanId.ToHexString()));
        });
    }

    private static LogEvent CreateLogEvent() =>
        new(DateTimeOffset.UtcNow, LogEventLevel.Information, null, MessageTemplate.Empty, []);

    private sealed class PropertyFactory : ILogEventPropertyFactory
    {
        public LogEventProperty CreateProperty(string name, object? value, bool destructureObjects = false) =>
            new(name, new ScalarValue(value));
    }
}
