using Microsoft.AspNetCore.Diagnostics.HealthChecks;

namespace worker.Host.Configuration;

public static class WebApplicationExtensions
{
    public static WebApplication UseWorkerHealthChecks(this WebApplication app)
    {
        app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => false });
        app.MapHealthChecks("/ready");
        return app;
    }
}
