using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using shubcord.Logging;
using worker.Infrastructure;

var prepareDeployment = args is ["--prepare-deployment"];
var builder = WebApplication.CreateBuilder(prepareDeployment ? [] : args);
builder.AddShubcordLogging();
builder.Services.AddWorker(builder.Configuration, deployTopologyOnly: prepareDeployment);
builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService(builder.Configuration["OTEL_SERVICE_NAME"] ?? "worker"))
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
app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/ready");
await app.RunAsync();
