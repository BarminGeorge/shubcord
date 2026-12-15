using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http.Connections;
using realtime.Host.Transport;
using shubcord.Logging;

namespace realtime.Host.Configuration;

public static class WebApplicationExtensions
{
    public static WebApplication UseRealtime(this WebApplication app)
    {
        app.UseShubcordRequestLogging();
        app.UseWebSockets();
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments("/hub", out var remaining))
            {
                var query = context.Request.Query;
                if (query.TryGetValue("access_token", out var values))
                {
                    context.Request.QueryString = QueryString.Empty;
                    if (values.Count == 1 && values[0] is { Length: 64 } value)
                        context.Items[TicketAuthenticationHandler.TicketItem] = value;
                }

                if (remaining.StartsWithSegments("/negotiate"))
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }

                if ((!remaining.HasValue || remaining == "/") &&
                    (!context.WebSockets.IsWebSocketRequest || query.ContainsKey("id")))
                {
                    context.Response.StatusCode = StatusCodes.Status400BadRequest;
                    return;
                }
            }

            await next(context);
        });
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapPost("/hub/ticket", TicketEndpoint.IssueAsync).RequireAuthorization("IssueTicket");
        app.MapHub<RealtimeHub>("/hub", options =>
        {
            options.Transports = HttpTransportType.WebSockets;
            options.CloseOnAuthenticationExpiration = true;
        }).RequireAuthorization("ConnectRealtime");
        app.MapPrometheusScrapingEndpoint();
        app.RestrictMetricsToLocalPort(app.Configuration.GetValue<int?>("Metrics:Port"));
        app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = check => check.Tags.Contains("live") });
        var readiness = new HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains("ready")
        };
        app.MapHealthChecks("/ready", readiness);
        app.MapHealthChecks("/readiness", readiness);

        return app;
    }
}
