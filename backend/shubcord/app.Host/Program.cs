using app.Application.Configuration;
using app.Infrastructure.Configuration;
using app.Infrastructure.Observability;
using app.WebAPI.Configuration;
using Microsoft.Extensions.Configuration;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using shubcord.Logging;

namespace app.Host;

public sealed class Program
{
    private Program()
    {
    }

    public static async Task Main(string[] args)
    {
        var applyMigrations = args is ["--apply-migrations"];
        var builder = WebApplication.CreateBuilder(applyMigrations ? [] : args);
        builder.AddShubcordLogging();
        ConfigureServices(builder.Services, builder.Configuration);
        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(builder.Configuration["OTEL_SERVICE_NAME"] ?? "app"))
            .WithMetrics(metrics => metrics
                .AddMeter(BusinessMetrics.MeterName, AppMetricsReporter.MeterName, "Npgsql")
                .AddView("shubcord.business.message.length", new ExplicitBucketHistogramConfiguration
                {
                    Boundaries = [0, 10, 25, 50, 100, 250, 500, 1000, 2000, 4000]
                })
                .AddPrometheusExporter())
            .WithTracing(tracing =>
            {
                tracing.AddAspNetCoreInstrumentation(options =>
                    options.Filter = context => context.Request.Path.Value is not
                        ("/health" or "/ready" or "/api/health" or "/metrics"));
                tracing.AddSource("MassTransit", "Npgsql");
                if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
                    tracing.AddOtlpExporter();
            });

        var app = builder.Build();
        if (applyMigrations)
        {
            await using var scope = app.Services.CreateAsyncScope();
            await scope.ServiceProvider.MigrateDatabasesAsync(CancellationToken.None);
            return;
        }

        ConfigureApp(app);

        await app.RunAsync();
    }

    private static void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddInfrastructure(configuration);
        services.AddApplication();
        services.AddWeb(configuration);
    }

    private static void ConfigureApp(WebApplication app)
    {
        app.UseShubcordRequestLogging();
        app.UseWeb();

        var metrics = app.MapPrometheusScrapingEndpoint();
        if (app.Configuration.GetValue<int?>("Metrics:Port") is { } metricsPort)
            metrics.RequireHost($"*:{metricsPort}");

        if (app.Environment.IsDevelopment())
            app.UseWebDevelopment();
    }
}
