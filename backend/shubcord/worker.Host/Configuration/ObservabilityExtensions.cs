using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace worker.Host.Configuration;

public static class ObservabilityExtensions
{
    public static IServiceCollection AddWorkerObservability(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(configuration["OTEL_SERVICE_NAME"] ?? "worker"))
            .WithTracing(tracing =>
            {
                tracing.AddSource("MassTransit", "Npgsql");
                if (!string.IsNullOrWhiteSpace(configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
                    tracing.AddOtlpExporter();
            });

        return services;
    }
}
