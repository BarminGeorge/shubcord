using OpenTelemetry.Resources;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using shubcord.Logging;
using realtime.Host.Integrations;

namespace realtime.Host.Configuration;

public static class ObservabilityExtensions
{
    public static WebApplicationBuilder AddObservability(this WebApplicationBuilder builder)
    {
        builder.AddShubcordLogging();

        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService("shubcord-realtime").AddEnvironmentVariableDetector())
            .WithMetrics(metrics => metrics.AddMeter("Microsoft.AspNetCore.Hosting", RealtimeMessaging.MeterName)
                .AddView("http.server.request.duration", new ExplicitBucketHistogramConfiguration
                {
                    TagKeys = ["http.request.method", "http.response.status_code", "http.route"]
                })
                .AddPrometheusExporter())
            .WithTracing(tracing => tracing
                .AddAspNetCoreInstrumentation(options =>
                {
                    options.EnrichWithHttpResponse = (activity, _) => activity.SetTag("url.query", null);
                })
                .AddHttpClientInstrumentation()
                .AddOtlpExporter());

        return builder;
    }
}
