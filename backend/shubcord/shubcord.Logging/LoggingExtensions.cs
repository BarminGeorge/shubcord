using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;

namespace shubcord.Logging;

public static class LoggingExtensions
{
    private static readonly string[] ExcludedPaths =
        ["/health", "/ready", "/api/health", "/metrics", "/internal/v1/ready"];

    public static WebApplicationBuilder AddShubcordLogging(this WebApplicationBuilder builder)
    {
        builder.Services.AddSerilog((services, logger) => logger
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
            .MinimumLevel.Override("System.Net.Http.HttpClient", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore.Database.Command", LogEventLevel.Warning)
            .ReadFrom.Configuration(builder.Configuration)
            .ReadFrom.Services(services)
            .Enrich.FromLogContext()
            .Enrich.With<ActivityLogEnricher>()
            .WriteTo.Console(new RenderedCompactJsonFormatter()));

        return builder;
    }

    public static WebApplication UseShubcordRequestLogging(this WebApplication app, bool includeProbeRequests = false)
    {
        var logProbeRequests = includeProbeRequests || app.Environment.IsDevelopment();
        app.UseMiddleware<CorrelationIdMiddleware>();
        app.UseWhen(
            context => logProbeRequests || !IsExcluded(context.Request.Path),
            branch => branch.UseSerilogRequestLogging());

        return app;
    }

    private static bool IsExcluded(PathString path) =>
        ExcludedPaths.Any(excluded => path.StartsWithSegments(excluded));
}
