using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Serilog;

namespace realtime.Host.Configuration;

public static class WebApplicationExtensions
{
    public static WebApplication UseRealtime(this WebApplication app)
    {
        app.UseSerilogRequestLogging();
        app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => false });
        app.MapHealthChecks("/ready", new HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains("ready")
        });

        return app;
    }
}
