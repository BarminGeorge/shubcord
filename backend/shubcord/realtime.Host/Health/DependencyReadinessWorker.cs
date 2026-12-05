using MassTransit;
using realtime.Host.Integrations;
using realtime.Host.Transport;

namespace realtime.Host.Health;

internal sealed class DependencyReadinessWorker(
    IBusControl bus,
    AppUserDirectory directory,
    RealtimeHealth health,
    RealtimeSender sender,
    TimeProvider clock,
    ILogger<DependencyReadinessWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2), clock);
            var failures = 0;
            do
            {
                if (!health.IsReady)
                    await health.PublishAvailabilityAsync(sender, stoppingToken);

                var available = bus.CheckHealth().Status == BusHealthStatus.Healthy &&
                    await CheckAppAsync(stoppingToken);
                failures = available ? 0 : Math.Min(failures + 1, 2);
                if (available || failures == 2)
                    health.Ready = available;

                await health.PublishAvailabilityAsync(sender, stoppingToken);
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "The realtime readiness worker stopped.");
            await health.FailAsync(sender, stoppingToken);
        }
    }

    private async Task<bool> CheckAppAsync(CancellationToken cancellationToken)
    {
        try
        {
            await directory.CheckAsync(cancellationToken);
            return true;
        }
        catch (Exception exception) when (AppUserDirectory.IsUnavailable(exception, cancellationToken))
        {
            return false;
        }
    }
}
