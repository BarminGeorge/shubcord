using System.Globalization;
using app.Infrastructure.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RabbitMQ.Client;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;

namespace worker.Host.Tests;

[TestFixture]
[NonParallelizable]
public class PrepareDeploymentTests
{
    [Test]
    public async Task PrepareDeployment_DeclaresWorkerQueue()
    {
        await using var postgres = new PostgreSqlBuilder("postgres:16-alpine").Build();
        await using var rabbitMq = new RabbitMqBuilder("rabbitmq:3.13-alpine").Build();
        await Task.WhenAll(postgres.StartAsync(), rabbitMq.StartAsync());
        await ApplyAppMigrationsAsync(postgres.GetConnectionString());

        using var environment = new TestEnvironment(new Dictionary<string, string?>
        {
            ["ConnectionStrings__Postgres"] = postgres.GetConnectionString(),
            ["RabbitMq__Host"] = rabbitMq.Hostname,
            ["RabbitMq__Port"] = rabbitMq.GetMappedPublicPort(5672).ToString(CultureInfo.InvariantCulture),
            ["RabbitMq__Username"] = "rabbitmq",
            ["RabbitMq__Password"] = "rabbitmq"
        });

        await Program.Main(["--prepare-deployment"]);

        var factory = new ConnectionFactory
        {
            HostName = rabbitMq.Hostname,
            Port = rabbitMq.GetMappedPublicPort(5672),
            UserName = "rabbitmq",
            Password = "rabbitmq"
        };
        await using var connection = await factory.CreateConnectionAsync();
        await using var channel = await connection.CreateChannelAsync();
        var queue = await channel.QueueDeclarePassiveAsync("shubcord-worker");

        Assert.That(queue.QueueName, Is.EqualTo("shubcord-worker"));
    }

    private static async Task ApplyAppMigrationsAsync(string connectionString)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Postgres"] = connectionString
            })
            .Build();

        await using var app = new ServiceCollection().AddInfrastructure(configuration).BuildServiceProvider();
        await using var scope = app.CreateAsyncScope();
        await scope.ServiceProvider.MigrateDatabasesAsync(CancellationToken.None);
    }
}
