using app.Application.Contracts.Events;
using app.Infrastructure.Persistence;
using MassTransit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace app.Infrastructure.Messaging;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddMessaging(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(sp =>
            RabbitMqOptions.FromConfiguration(sp.GetRequiredService<IConfiguration>()));

        services.AddMassTransit(bus =>
        {
            bus.AddEntityFrameworkOutbox<AppDbContext>(outbox =>
            {
                outbox.UsePostgres();
                outbox.UseBusOutbox();
                outbox.QueryDelay = TimeSpan.FromSeconds(1);
            });

            bus.UsingRabbitMq((context, rabbitMq) =>
            {
                var options = context.GetRequiredService<RabbitMqOptions>();

                rabbitMq.Host(options.Host, options.Port, options.VirtualHost, host =>
                {
                    host.Username(options.Username);
                    host.Password(options.Password);
                });

                ConfigureMessageTopology(rabbitMq);
                rabbitMq.ConfigureEndpoints(context);
            });
        });

        services.AddHostedService<RabbitMqTopologyHostedService>();

        return services;
    }

    private static void ConfigureMessageTopology(IRabbitMqBusFactoryConfigurator rabbitMq)
    {
        rabbitMq.Message<ServerCreated>(message =>
            message.SetEntityName(MessagingTopology.ServerCreatedExchange));
        rabbitMq.Message<ChannelCreated>(message =>
            message.SetEntityName(MessagingTopology.ChannelCreatedExchange));
        rabbitMq.Message<InviteCreated>(message =>
            message.SetEntityName(MessagingTopology.InviteCreatedExchange));
        rabbitMq.Message<MemberJoined>(message =>
            message.SetEntityName(MessagingTopology.MemberJoinedExchange));
        rabbitMq.Message<MemberLeft>(message =>
            message.SetEntityName(MessagingTopology.MemberLeftExchange));
        rabbitMq.Message<MessageCreated>(message =>
            message.SetEntityName(MessagingTopology.MessageCreatedExchange));
        rabbitMq.Message<MessageEdited>(message =>
            message.SetEntityName(MessagingTopology.MessageEditedExchange));
        rabbitMq.Message<MessageDeleted>(message =>
            message.SetEntityName(MessagingTopology.MessageDeletedExchange));
    }
}
