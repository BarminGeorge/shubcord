using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace realtime.Host.Health;

public sealed class ImplementationReadinessCheck : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(HealthCheckResult.Unhealthy(
            "Realtime scenarios and app/RabbitMQ integration are not implemented yet."));
    }
}
