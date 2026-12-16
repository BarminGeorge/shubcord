using System.Net;
using app.Application.Contracts.Events;
using app.Infrastructure.Configuration;
using MassTransit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;
using worker.Infrastructure;

namespace worker.Host.Tests;

[TestFixture]
public class WorkerHostTests
{
    private PostgreSqlContainer postgres = null!;
    private RabbitMqContainer rabbitMq = null!;
    private WorkerWebApplicationFactory factory = null!;

    [OneTimeSetUp]
    public async Task StartAsync()
    {
        postgres = new PostgreSqlBuilder("postgres:16-alpine").Build();
        rabbitMq = new RabbitMqBuilder("rabbitmq:3.13-alpine").Build();
        await Task.WhenAll(postgres.StartAsync(), rabbitMq.StartAsync());
        await ApplyMigrationsAsync(postgres.GetConnectionString());
        factory = new WorkerWebApplicationFactory(postgres.GetConnectionString(), rabbitMq);
    }

    [OneTimeTearDown]
    public async Task StopAsync()
    {
        if (factory is not null)
            await factory.DisposeAsync();
        await rabbitMq.DisposeAsync();
        await postgres.DisposeAsync();
    }

    [Test]
    public async Task Health_IsAlwaysHealthy()
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/health");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task Ready_IsHealthyAfterMigrations()
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/ready");
        using var alias = await client.GetAsync("/readiness");
        Assert.That(alias.StatusCode, Is.EqualTo(response.StatusCode));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task Ready_ReturnsServiceUnavailableWhenDependencyIsDegraded()
    {
        await using var degradedFactory = new WorkerWebApplicationFactory(
            postgres.GetConnectionString(), rabbitMq, degraded: true);

        using var client = degradedFactory.CreateClient();
        using var response = await client.GetAsync("/ready");
        using var alias = await client.GetAsync("/readiness");
        Assert.That(alias.StatusCode, Is.EqualTo(response.StatusCode));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
    }

    [Test]
    public async Task Consumer_ProjectsEventPublishedToExchange()
    {
        using var client = factory.CreateClient();

        var publisher = Bus.Factory.CreateUsingRabbitMq(cfg =>
        {
            cfg.Host(rabbitMq.Hostname, rabbitMq.GetMappedPublicPort(5672), "/", host =>
            {
                host.Username("rabbitmq");
                host.Password("rabbitmq");
            });
            cfg.Message<ServerCreated>(message =>
                message.SetEntityName(MessagingTopology.ServerCreatedExchange));
        });

        await publisher.StartAsync(CancellationToken.None);
        try
        {
            var now = DateTimeOffset.UtcNow;
            var owner = Guid.NewGuid();
            var server = Guid.NewGuid();
            var channel = Guid.NewGuid();
            var created = new ServerCreated(Guid.NewGuid(), 1, now, owner, server, "Server", now)
            {
                ActorDisplayName = "Owner",
                DefaultChannelId = channel,
                ChannelName = "general"
            };

            await publisher.Publish(created, CancellationToken.None);

            Assert.That(await WaitForProjectionAsync(created.EventId), Is.True,
                "Event was not projected within the timeout.");

            await using var connection = new NpgsqlConnection(postgres.GetConnectionString());
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand("""
                SELECT
                    (SELECT count(*) FROM read_model.user_server WHERE user_id = @owner AND server_id = @server),
                    (SELECT count(*) FROM read_model.server_member_view
                     WHERE user_id = @owner AND server_id = @server AND is_owner),
                    (SELECT channel_name FROM read_model.server_channel WHERE channel_id = @channel);
                """, connection);
            command.Parameters.AddWithValue("owner", owner);
            command.Parameters.AddWithValue("server", server);
            command.Parameters.AddWithValue("channel", channel);

            await using var reader = await command.ExecuteReaderAsync();
            Assert.That(await reader.ReadAsync(), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(reader.GetInt64(0), Is.EqualTo(1));
                Assert.That(reader.GetInt64(1), Is.EqualTo(1));
                Assert.That(reader.GetString(2), Is.EqualTo("general"));
            });
        }
        finally
        {
            await publisher.StopAsync(CancellationToken.None);
        }
    }

    [Test]
    public async Task Ready_IsUnhealthyWhenProjectionSchemaIsMissing()
    {
        var connectionString = await CreateDatabaseAsync("worker_host_missing");
        await using var missingFactory = new WorkerWebApplicationFactory(connectionString, rabbitMq);

        using var client = missingFactory.CreateClient();
        using var response = await client.GetAsync("/ready");
        using var alias = await client.GetAsync("/readiness");
        Assert.That(alias.StatusCode, Is.EqualTo(response.StatusCode));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
    }

    private static async Task ApplyMigrationsAsync(string connectionString)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Postgres"] = connectionString,
                ["RabbitMq:Host"] = "localhost",
                ["RabbitMq:Username"] = "rabbitmq",
                ["RabbitMq:Password"] = "rabbitmq"
            })
            .Build();

        await using var app = new ServiceCollection().AddInfrastructure(configuration).BuildServiceProvider();
        await using (var scope = app.CreateAsyncScope())
            await scope.ServiceProvider.MigrateDatabasesAsync(CancellationToken.None);

        await using var worker = new ServiceCollection().AddWorker(configuration).BuildServiceProvider();
        await worker.MigrateReadModelAsync(CancellationToken.None);
    }

    private async Task<bool> WaitForProjectionAsync(Guid eventId)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < deadline)
        {
            await using var connection = new NpgsqlConnection(postgres.GetConnectionString());
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand(
                "SELECT EXISTS (SELECT 1 FROM read_model.server_journal_entry WHERE event_id = @id);",
                connection);
            command.Parameters.AddWithValue("id", eventId);
            if (await command.ExecuteScalarAsync() is true)
                return true;

            await Task.Delay(100);
        }

        return false;
    }

    private async Task<string> CreateDatabaseAsync(string prefix)
    {
        var name = $"{prefix}_{Guid.NewGuid():N}";
        var adminConnectionString = postgres.GetConnectionString();
        await using (var connection = new NpgsqlConnection(adminConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"CREATE DATABASE \"{name}\";", connection);
            await command.ExecuteNonQueryAsync();
        }

        return new NpgsqlConnectionStringBuilder(adminConnectionString) { Database = name }.ConnectionString;
    }
}
