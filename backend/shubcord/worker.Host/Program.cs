using shubcord.Logging;
using worker.Host.Configuration;
using worker.Infrastructure;

namespace worker.Host;

public partial class Program
{
    public static async Task Main(string[] args)
    {
        var prepareDeployment = args is ["--prepare-deployment"];
        var builder = WebApplication.CreateBuilder(prepareDeployment ? [] : args);
        await using var app = Build(builder, deployTopologyOnly: prepareDeployment);

        if (prepareDeployment)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(4));
            await app.Services.PrepareWorkerDeploymentAsync(timeout.Token);
            return;
        }

        await app.RunAsync();
    }

    internal static WebApplication Build(WebApplicationBuilder builder, bool deployTopologyOnly)
    {
        builder.AddShubcordLogging();
        builder.Services.AddWorkerObservability(builder.Configuration);
        builder.Services.AddWorker(builder.Configuration, deployTopologyOnly);

        var app = builder.Build();
        app.UseShubcordRequestLogging();
        app.MapPrometheusScrapingEndpoint();
        app.RestrictMetricsToLocalPort(app.Configuration.GetValue<int?>("Metrics:Port"));
        app.UseWorkerHealthChecks();
        return app;
    }
}
