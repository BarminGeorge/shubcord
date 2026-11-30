using System.Diagnostics;
using Serilog.Core;
using Serilog.Events;

namespace shubcord.Logging;

// Serilog already exposes trace/span as @tr/@sp; this enricher only duplicates them under the names required by docs/logging.md.
public sealed class ActivityLogEnricher : ILogEventEnricher
{
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        var activity = Activity.Current;
        if (activity is null)
            return;

        if (activity.TraceId != default)
            logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty("traceId", activity.TraceId.ToHexString()));

        if (activity.SpanId != default)
            logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty("spanId", activity.SpanId.ToHexString()));
    }
}
