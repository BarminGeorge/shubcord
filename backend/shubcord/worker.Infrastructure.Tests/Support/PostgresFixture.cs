using Testcontainers.PostgreSql;

namespace worker.Infrastructure.Tests;

[SetUpFixture]
public sealed class PostgresFixture
{
    public static PostgreSqlContainer Postgres { get; private set; } = null!;

    [OneTimeSetUp]
    public async Task StartAsync()
    {
        Postgres = new PostgreSqlBuilder("postgres:16-alpine").Build();
        await Postgres.StartAsync();
    }

    [OneTimeTearDown]
    public async Task StopAsync() => await Postgres.DisposeAsync();
}
