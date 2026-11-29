using Microsoft.Extensions.Diagnostics.HealthChecks;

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
