using realtime.Host.Health;

namespace realtime.Host.Application;

internal sealed class MembershipRetryWorker(
    MembershipChecks membership,
    RealtimeHealth health,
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
            health.Failed = true;
            logger.LogError(exception, "The realtime membership retry worker stopped.");
        }
    }
}
