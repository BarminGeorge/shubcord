using System.Diagnostics.Metrics;
using app.Application.Contracts.Events;
using MassTransit;
using Microsoft.Extensions.Logging;
using realtime.Host.Transport;

namespace realtime.Host.Integrations;

internal static class RealtimeMessaging
{
    public static void AddRealtimeMessaging(this IServiceCollection services, IConfiguration configuration)
    {
        if (configuration["RabbitMq:Host"] is not { Length: > 0 } host)
            return;

        services.AddMassTransit(bus =>
        {
            bus.AddConsumer<RealtimeEventConsumer>();
            bus.AddReceiveObserver<RealtimeReceiveObserver>();
            bus.UsingRabbitMq((context, rabbit) =>
            {
                rabbit.Host(host, configuration.GetValue<ushort?>("RabbitMq:Port") ?? 5672,
                    configuration["RabbitMq:VirtualHost"] ?? "/", options =>
                    {
                        options.Username(configuration["RabbitMq:Username"]!);
                        options.Password(configuration["RabbitMq:Password"]!);
                    });

                rabbit.ReceiveEndpoint(MessagingTopology.RealtimeQueue, endpoint =>
                {
                    endpoint.ConfigureConsumeTopology = false;
                    foreach (var binding in MessagingTopology.Events.Where(binding => binding.Realtime))
                        endpoint.Bind(binding.ExchangeName);

                    endpoint.UseMessageRetry(retry =>
                    {
                        retry.Ignore<InvalidDataException>();
                        retry.Intervals(TimeSpan.FromMilliseconds(200), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3));
                    });
                    endpoint.ConfigureConsumer<RealtimeEventConsumer>(context);
                });
            });
        });
    }

    private sealed class RealtimeReceiveObserver(IMeterFactory meterFactory, ILogger<RealtimeReceiveObserver> logger)
        : IReceiveObserver
    {
        private readonly Counter<long> delivered = meterFactory.Create(RealtimeSender.Name)
            .CreateCounter<long>("shubcord.realtime.consume.delivered");
        private readonly Counter<long> skipped = meterFactory.Create(RealtimeSender.Name)
            .CreateCounter<long>("shubcord.realtime.consume.skipped");
        private readonly Counter<long> errors = meterFactory.Create(RealtimeSender.Name)
            .CreateCounter<long>("shubcord.realtime.consume.errors");

        public Task PreReceive(ReceiveContext context) => Task.CompletedTask;
        public Task PostReceive(ReceiveContext context)
        {
            if (context.IsFaulted)
                errors.Add(1);
            else if (context.IsDelivered)
                delivered.Add(1);
            else
            {
                skipped.Add(1);
                logger.LogWarning("Realtime skipped a broker message because no consumer matched its type {MessageTypes}.",
                    context.TransportHeaders.Get<string>(MessageHeaders.MessageType) ?? "(unknown)");
            }
            return Task.CompletedTask;
        }
        public Task PostConsume<T>(ConsumeContext<T> context, TimeSpan duration, string consumerType) where T : class =>
            Task.CompletedTask;
        public Task ConsumeFault<T>(ConsumeContext<T> context, TimeSpan duration, string consumerType, Exception exception)
            where T : class => Task.CompletedTask;
        public Task ReceiveFault(ReceiveContext context, Exception exception)
        {
            errors.Add(1);
            logger.LogWarning(exception, "Realtime failed to process a broker message on {InputAddress}.",
                context.InputAddress);
            return Task.CompletedTask;
        }
    }
}
