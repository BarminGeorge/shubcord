using MassTransit;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using realtime.Host.Application;
using realtime.Host.Integrations;
using realtime.Host.Transport;

namespace realtime.Host.Health;

internal sealed class RealtimeHealth(bool requireDependencies) : IHealthCheck
{
    public RealtimeHealth() : this(true) { }

    public volatile bool Ready;
    public volatile bool Failed;
    private object? appAuthorizationFailure;

    public object? AppAuthorizationFailure => Volatile.Read(ref appAuthorizationFailure);
    public bool IsReady => Ready && !Failed && AppAuthorizationFailure is null;
    public bool AllowHubMethods => !requireDependencies || IsReady;

    public bool MarkAppAuthorizationFailure() => Interlocked.Exchange(ref appAuthorizationFailure, new object()) is null;

    public void ClearAppAuthorizationFailure(object? observedFailure) =>
        Interlocked.CompareExchange(ref appAuthorizationFailure, null, observedFailure);

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken) =>
        Task.FromResult(!Failed && (!context.Registration.Tags.Contains("ready") || IsReady)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("Realtime is unavailable."));
}

internal sealed class RealtimeBackgroundService(
    IServiceProvider services,
    AppUserDirectory directory,
    MembershipChecks membership,
    RealtimeHealth health,
    RealtimeSender sender,
    ILogger<RealtimeBackgroundService> logger) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(RunAsync(ProbeAsync, stoppingToken), RunAsync(RetryAsync, stoppingToken));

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

    private async Task ProbeAsync(CancellationToken cancellationToken)
    {
        var bus = services.GetService<IBusControl>();
        if (bus is null)
        {
            logger.LogWarning("RabbitMq:Host is not configured. Realtime stays not ready and rejects hub methods.");
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        var failures = 0;
        var announcedReady = health.IsReady;
        do
        {
            if (announcedReady && !health.IsReady && !health.Failed)
            {
                await sender.BroadcastAvailabilityAsync(false, cancellationToken);
                announcedReady = false;
            }

            var available = bus.CheckHealth().Status == BusHealthStatus.Healthy;
            if (available)
            {
                try
                {
                    await directory.CheckAsync(cancellationToken);
                }
                catch (Exception exception) when (AppUserDirectory.IsUnavailable(exception, cancellationToken))
                {
                    available = false;
                }
            }

            failures = available ? 0 : Math.Min(failures + 1, 2);
            if (available || failures == 2)
                health.Ready = available;
            var ready = health.IsReady;
            if (ready != announcedReady && !health.Failed)
            {
                await sender.BroadcastAvailabilityAsync(ready, cancellationToken);
                announcedReady = ready;
            }
        } while (await timer.WaitForNextTickAsync(cancellationToken));
    }
}
