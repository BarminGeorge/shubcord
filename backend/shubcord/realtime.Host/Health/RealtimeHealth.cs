using Microsoft.Extensions.Diagnostics.HealthChecks;
using realtime.Host.Application;
using realtime.Host.Transport;

namespace realtime.Host.Health;

internal sealed class RealtimeHealth(bool requireDependencies) : IHealthCheck
{
    public RealtimeHealth() : this(false) { }

    public volatile bool Ready;
    public volatile bool Failed;

    public bool AllowHubMethods => !requireDependencies || Ready && !Failed;

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken) =>
        Task.FromResult(!Failed && (!context.Registration.Tags.Contains("ready") || Ready)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("Realtime is unavailable."));
}

internal sealed class RealtimeBackgroundService(
    MembershipChecks membership,
    RealtimeHealth health,
    RealtimeSender sender,
    ILogger<RealtimeBackgroundService> logger) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        RunAsync(RetryAsync, stoppingToken);

    private async Task RunAsync(Func<CancellationToken, Task> loop, CancellationToken stoppingToken)
    {
        try
        {
            await loop(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            health.Failed = true;
            logger.LogError(exception, "A realtime background task stopped.");
            await sender.BroadcastAvailabilityAsync(false, CancellationToken.None);
        }
    }

    private async Task RetryAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(500));
        while (await timer.WaitForNextTickAsync(cancellationToken))
            await membership.RetryAsync(cancellationToken);
    }
}
