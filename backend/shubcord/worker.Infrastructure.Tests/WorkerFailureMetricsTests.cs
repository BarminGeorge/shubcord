using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using app.Application.Contracts.Events;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using MassTransit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using worker.Infrastructure;
using worker.Infrastructure.Observability;

namespace worker.Infrastructure.Tests;

[TestFixture]
[Category("Integration")]
[NonParallelizable]
public sealed class WorkerFailureMetricsTests
{
    [Test]
    public async Task EventSentToErrorQueueIncrementsFailureCounterOnce()
    {
        const ushort amqpPort = 5672;
        await using var rabbit = new ContainerBuilder("rabbitmq:3-management-alpine")
            .WithPortBinding(amqpPort, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilInternalTcpPortIsAvailable(amqpPort))
            .Build();
        await rabbit.StartAsync();

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Postgres"] =
                    "Host=localhost;Port=5432;Database=shubcord;Username=postgres;Password=postgres",
                ["RabbitMq:Host"] = rabbit.Hostname,
                ["RabbitMq:Port"] = rabbit.GetMappedPublicPort(amqpPort).ToString(),
                ["RabbitMq:Username"] = "guest",
                ["RabbitMq:Password"] = "guest"
            })
            .Build();

        var failures = new ConcurrentQueue<long>();
        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, meterListener) =>
            {
                if (instrument.Meter.Name == WorkerMetrics.MeterName &&
                    instrument.Name == "shubcord.worker.failures")
                    meterListener.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((_, value, tags, _) =>
        {
            foreach (var tag in tags)
            {
                if (tag.Key == "event" && Equals(tag.Value, nameof(ServerCreated)))
                    failures.Enqueue(value);
            }
        });
        listener.Start();

        await using var provider = new ServiceCollection().AddWorker(configuration).BuildServiceProvider();
        var bus = provider.GetRequiredService<IBusControl>();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await bus.StartAsync(timeout.Token);
        try
        {
            var endpoint = await bus.GetSendEndpoint(new Uri($"exchange:{MessagingTopology.ServerCreatedExchange}"));
            var now = DateTimeOffset.UtcNow;
            await endpoint.Send(
                new ServerCreated(Guid.NewGuid(), 2, now, Guid.NewGuid(), Guid.NewGuid(), "server", now),
                timeout.Token);

            await WaitForErrorQueueAsync(rabbit, timeout.Token);
            await WaitForFailureAsync(failures, timeout.Token);
            await Task.Delay(TimeSpan.FromSeconds(1), timeout.Token);

            Assert.That(failures, Is.EqualTo(new[] { 1L }));
        }
        finally
        {
            await bus.StopAsync(timeout.Token);
        }
    }

    private static async Task WaitForErrorQueueAsync(IContainer rabbit, CancellationToken token)
    {
        while (true)
        {
            var result = await rabbit.ExecAsync(
                ["rabbitmqctl", "list_queues", "name", "messages_ready", "--quiet"], token);
            if (result.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Contains("shubcord-worker_error\t1"))
                return;

            await Task.Delay(150, token);
        }
    }

    private static async Task WaitForFailureAsync(ConcurrentQueue<long> failures, CancellationToken token)
    {
        while (failures.IsEmpty)
            await Task.Delay(50, token);
    }
}
