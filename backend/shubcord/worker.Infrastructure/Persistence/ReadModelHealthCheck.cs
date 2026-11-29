using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace worker.Infrastructure.Persistence;

internal sealed class ReadModelHealthCheck(NpgsqlDataSource dataSource) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        await using var command = dataSource.CreateCommand("SELECT 1 FROM read_model.message_state LIMIT 1;");
        await command.ExecuteScalarAsync(cancellationToken);
        return HealthCheckResult.Healthy();
    }
}
