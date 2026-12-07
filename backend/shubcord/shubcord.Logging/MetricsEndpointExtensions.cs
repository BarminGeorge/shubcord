using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace shubcord.Logging;

public static class MetricsEndpointExtensions
{
    public static void RestrictMetricsToLocalPort(this WebApplication app, int? metricsPort)
    {
        if (metricsPort is not { } port)
            return;

        app.Use((context, next) =>
        {
            if (context.Request.Path.StartsWithSegments("/metrics") &&
                context.Connection.LocalPort != port)
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return Task.CompletedTask;
            }

            return next(context);
        });
    }
}
