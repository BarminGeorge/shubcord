using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;
using worker.Infrastructure.Persistence;

namespace worker.Infrastructure.Tests;

[TestFixture]
public class HealthCheckTests
{
    [Test]
    public async Task Healthy_WhenProjectionSchemaExists()
    {
        await using var worker = await TestWorker.CreateAsync(PostgresFixture.Postgres.GetConnectionString());
        var check = new ReadModelHealthCheck(worker.Services.GetRequiredService<NpgsqlDataSource>());

        var result = await check.CheckHealthAsync(Context(check));

        Assert.That(result.Status, Is.EqualTo(HealthStatus.Healthy));
    }

    [Test]
    public async Task Throws_WhenProjectionSchemaIsMissing()
    {
        var connectionString = await PostgresDatabases.CreateAsync("worker_health_missing");
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        var check = new ReadModelHealthCheck(dataSource);

        Assert.ThrowsAsync<PostgresException>(async () => await check.CheckHealthAsync(Context(check)));
    }

    private static HealthCheckContext Context(ReadModelHealthCheck check) => new()
    {
        Registration = new HealthCheckRegistration("read-model", check, HealthStatus.Unhealthy, tags: null)
    };
}
