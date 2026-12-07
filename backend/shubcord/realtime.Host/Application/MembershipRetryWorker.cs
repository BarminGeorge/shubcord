using realtime.Host.Health;
using realtime.Host.Transport;

namespace realtime.Host.Application;

internal sealed class MembershipRetryWorker(
    MembershipChecks membership,
    RealtimeHealth health,
    RealtimeSender sender,
    TimeProvider clock,
    ILogger<MembershipRetryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(500), clock);
            while (await timer.WaitForNextTickAsync(stoppingToken))
                await membership.RetryAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "The realtime membership retry worker stopped.");
            await health.FailAsync(sender, stoppingToken);
        }
    }
}
