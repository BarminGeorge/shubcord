using app.Application.Contracts.Events;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;

namespace app.Infrastructure.Messaging;

internal sealed class RabbitMqTopologyHostedService(
    RabbitMqOptions options,
    ILogger<RabbitMqTopologyHostedService> logger) : BackgroundService
{
    private static readonly string[] Queues = [MessagingTopology.WorkerQueue, MessagingTopology.RealtimeQueue];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var delay = TimeSpan.FromSeconds(1);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProvisionAsync(stoppingToken);
                logger.LogInformation(
                    "RabbitMQ topology is ready: queues {Queues}, exchanges {ExchangeCount}.",
                    string.Join(", ", Queues),
                    MessagingTopology.Events.Count);
                return;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                logger.LogWarning(
                    exception,
                    "Could not declare RabbitMQ topology, retrying in {Delay}.",
                    delay);

                await Task.Delay(delay, stoppingToken);
                delay = TimeSpan.FromSeconds(Math.Min(delay.TotalSeconds * 2, 30));
            }
        }
    }

    private async Task ProvisionAsync(CancellationToken ct)
    {
        var factory = new ConnectionFactory
        {
            HostName = options.Host,
            Port = options.Port,
            VirtualHost = options.VirtualHost,
            UserName = options.Username,
            Password = options.Password
        };

        await using var connection = await factory.CreateConnectionAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);

        foreach (var binding in MessagingTopology.Events)
        {
            await channel.ExchangeDeclareAsync(
                binding.ExchangeName,
                ExchangeType.Fanout,
                durable: true,
                autoDelete: false,
                arguments: null,
                passive: false,
                noWait: false,
                cancellationToken: ct);
        }

        foreach (var queue in Queues)
        {
            await channel.QueueDeclareAsync(
                queue,
                durable: true,
                exclusive: false,
                autoDelete: false,
                arguments: null,
                passive: false,
                noWait: false,
                cancellationToken: ct);
        }

        foreach (var binding in MessagingTopology.Events)
        {
            if (binding.Worker)
                await BindAsync(channel, binding.ExchangeName, MessagingTopology.WorkerQueue, ct);

            if (binding.Realtime)
                await BindAsync(channel, binding.ExchangeName, MessagingTopology.RealtimeQueue, ct);
        }
    }

    private static Task BindAsync(IChannel channel, string exchange, string queue, CancellationToken ct) =>
        channel.QueueBindAsync(
            queue,
            exchange,
            routingKey: string.Empty,
            arguments: null,
            noWait: false,
            cancellationToken: ct);
}
