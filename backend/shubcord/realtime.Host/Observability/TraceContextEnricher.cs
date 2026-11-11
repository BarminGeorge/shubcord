using System.Diagnostics;
using Serilog.Core;
using Serilog.Events;

namespace realtime.Host.Observability;

public sealed class TraceContextEnricher : ILogEventEnricher
{
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        var traceId = Activity.Current?.TraceId.ToString() ?? string.Empty;
        logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty("traceId", traceId));
        logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty("correlationId", traceId));
    }
}
