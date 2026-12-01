using OpenTelemetry.Resources;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using realtime.Host.Transport;

namespace realtime.Host.Configuration;

public static class ObservabilityExtensions
{
    public static WebApplicationBuilder AddObservability(this WebApplicationBuilder builder)
    {
        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService("shubcord-realtime").AddEnvironmentVariableDetector())
            .WithMetrics(metrics => metrics.AddMeter(RealtimeSender.Name, "Microsoft.AspNetCore.Hosting")
                .AddView("http.server.request.duration", new ExplicitBucketHistogramConfiguration
                {
                    TagKeys = ["http.request.method", "http.response.status_code", "http.route"]
                })
                .AddView("shubcord.realtime.message.delay", new ExplicitBucketHistogramConfiguration
                {
                    Boundaries = [0.005, 0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 5, 10]
                })
                .AddPrometheusExporter())
            .WithTracing(tracing => tracing
                .AddSource(RealtimeSender.Name, "MassTransit")
                .AddAspNetCoreInstrumentation(options =>
                {
                    options.EnrichWithHttpResponse = (activity, _) => activity.SetTag("url.query", null);
                })
                .AddHttpClientInstrumentation()
                .AddOtlpExporter());

        return builder;
    }
}
