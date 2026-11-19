using app.Infrastructure.Persistence;
using MassTransit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace app.Infrastructure.Messaging;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddMessaging(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var host = GetRequired(configuration, "RabbitMq:Host");
        var username = GetRequired(configuration, "RabbitMq:Username");
        var password = GetRequired(configuration, "RabbitMq:Password");
        var port = ParsePort(configuration["RabbitMq:Port"]);
        var virtualHost = configuration["RabbitMq:VirtualHost"] ?? "/";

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
                rabbitMq.Host(host, port, virtualHost, hostConfigurator =>
                {
                    hostConfigurator.Username(username);
                    hostConfigurator.Password(password);
                });

                rabbitMq.ConfigureEndpoints(context);
            });
        });

        return services;
    }

    private static string GetRequired(IConfiguration configuration, string key)
    {
        var value = configuration[key];

        return string.IsNullOrWhiteSpace(value)
            ? throw new InvalidOperationException($"Configuration value '{key}' is not set.")
            : value;
    }

    private static ushort ParsePort(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return 5672;

        return ushort.TryParse(value, out var port)
            ? port
            : throw new InvalidOperationException(
                $"Configuration value 'RabbitMq:Port' is not a valid port: '{value}'.");
    }
}
