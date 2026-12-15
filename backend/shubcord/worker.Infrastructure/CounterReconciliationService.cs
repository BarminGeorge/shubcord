using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using worker.Infrastructure.Persistence;

namespace worker.Infrastructure;

internal sealed class CounterReconciliationService(CounterJob job, ILogger<CounterReconciliationService> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        do
        {
            try
            {
                if (await job.TryClaimAsync(stoppingToken) is { } token)
                    await RunAsync(token, stoppingToken);
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(error, "Counter reconciliation failed, will retry after backoff or lease expiry.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task RunAsync(Guid token, CancellationToken ct)
    {
        try
        {
            if (!await job.ReconcileAsync(token, ct))
                logger.LogWarning("Counter reconciliation rolled back after losing its lease.");
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            await job.FailAsync(token, ct);
            throw;
        }
    }
}
