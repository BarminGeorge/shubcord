using app.Application.Configuration;
using app.Infrastructure.Configuration;
using app.WebAPI.Configuration;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace app.Host;

public static class Program
{
    public static async Task Main(string[] args)
    {
        var applyMigrations = args is ["--apply-migrations"];
        var builder = WebApplication.CreateBuilder(applyMigrations ? [] : args);
        builder.Services.ConfigureServices(builder.Configuration);
        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(builder.Configuration["OTEL_SERVICE_NAME"] ?? "app"))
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

        app.ConfigureApp();

        await app.RunAsync();
    }

    private static void ConfigureServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddInfrastructure(configuration);
        services.AddApplication();
        services.AddWeb(configuration);
    }

    private static void ConfigureApp(this WebApplication app)
    {
        app.UseWeb();

        if (app.Environment.IsDevelopment())
            app.UseWebDevelopment();
    }
}
