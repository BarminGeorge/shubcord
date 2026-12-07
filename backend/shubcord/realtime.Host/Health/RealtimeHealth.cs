using Microsoft.Extensions.Diagnostics.HealthChecks;
using realtime.Host.Transport;

namespace realtime.Host.Health;

internal sealed class RealtimeHealth(bool requireDependencies) : IHealthCheck, IDisposable
{
    public RealtimeHealth() : this(true) { }

    public volatile bool Ready;
    private volatile bool failed;
    private readonly SemaphoreSlim availabilityLock = new(1);
    private bool announcedReady;
    private object? appAuthorizationFailure;

    public object? AppAuthorizationFailure => Volatile.Read(ref appAuthorizationFailure);
    public bool IsReady => Ready && !failed && AppAuthorizationFailure is null;
    public bool AllowHubMethods => !failed && (!requireDependencies || IsReady);

    public bool MarkAppAuthorizationFailure() => Interlocked.Exchange(ref appAuthorizationFailure, new object()) is null;

    public void ClearAppAuthorizationFailure(object? observedFailure) =>
        Interlocked.CompareExchange(ref appAuthorizationFailure, null, observedFailure);

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken) =>
        Task.FromResult(!failed && (!context.Registration.Tags.Contains("ready") || IsReady)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("Realtime is unavailable."));

    public async Task PublishAvailabilityAsync(RealtimeSender sender, CancellationToken cancellationToken)
    {
        await availabilityLock.WaitAsync(cancellationToken);
        try
        {
            var ready = IsReady;
            if (announcedReady == ready)
                return;
            await sender.BroadcastAvailabilityAsync(ready, cancellationToken);
            announcedReady = ready;
        }
        finally
        {
            availabilityLock.Release();
        }
    }

    public Task FailAsync(RealtimeSender sender, CancellationToken cancellationToken)
    {
        failed = true;
        return PublishAvailabilityAsync(sender, cancellationToken);
    }

    public void Dispose() => availabilityLock.Dispose();
}
