using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Configuration;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using shubcord.Logging;
using worker.Infrastructure;
using worker.Infrastructure.Observability;

var prepareDeployment = args is ["--prepare-deployment"];
var builder = WebApplication.CreateBuilder(prepareDeployment ? [] : args);
builder.AddShubcordLogging();
builder.Services.AddWorker(builder.Configuration, deployTopologyOnly: prepareDeployment);
builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService(builder.Configuration["OTEL_SERVICE_NAME"] ?? "worker"))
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
        if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
            tracing.AddOtlpExporter();
    });

await using var app = builder.Build();
if (prepareDeployment)
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(4));
    await app.Services.PrepareWorkerDeploymentAsync(timeout.Token);
    return;
}

app.UseShubcordRequestLogging();
var metrics = app.MapPrometheusScrapingEndpoint();
if (app.Configuration.GetValue<int?>("Metrics:Port") is { } metricsPort)
    metrics.RequireHost($"*:{metricsPort}");
app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/ready");
await app.RunAsync();
