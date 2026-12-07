using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using worker.Infrastructure.Observability;

namespace worker.Host.Configuration;

public static class ObservabilityExtensions
{
    public static IServiceCollection AddWorkerObservability(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(configuration["OTEL_SERVICE_NAME"] ?? "worker"))
            .WithMetrics(metrics => metrics
                .AddMeter(WorkerMetrics.MeterName, "Npgsql")
                .AddView("shubcord.worker.duration", new ExplicitBucketHistogramConfiguration
                {
                    Boundaries = [0.005, 0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 5, 10]
                })
                .AddView("shubcord.worker.projection.lag", new ExplicitBucketHistogramConfiguration
                {
                    Boundaries = [0.005, 0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 5, 10]
                })
                .AddPrometheusExporter())
            .WithTracing(tracing =>
            {
                tracing.AddSource("MassTransit", "Npgsql");
                if (!string.IsNullOrWhiteSpace(configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
                    tracing.AddOtlpExporter();
            });

        return services;
    }
}
