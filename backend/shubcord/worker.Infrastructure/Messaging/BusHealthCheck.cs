using MassTransit;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace worker.Infrastructure.Messaging;

internal sealed class BusHealthCheck(IBusControl bus) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var health = bus.CheckHealth();

        var result = health.Status switch
        {
            BusHealthStatus.Healthy => HealthCheckResult.Healthy(health.Description),
            BusHealthStatus.Degraded => HealthCheckResult.Degraded(health.Description),
            _ => HealthCheckResult.Unhealthy(health.Description, health.Exception)
        };

        return Task.FromResult(result);
    }
}
