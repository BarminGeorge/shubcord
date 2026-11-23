using System.Globalization;
using MassTransit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using worker.Application.Projections;
using worker.Infrastructure.Messaging;
using worker.Infrastructure.Persistence;

namespace worker.Infrastructure;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddWorker(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException("Connection string 'Postgres' is not configured.");
        services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
        services.AddScoped<IProjectionStore, PostgresProjectionStore>();
        services.AddScoped<UpdateReadModel>();
        services.AddHealthChecks().AddCheck<ReadModelHealthCheck>("read-model");

        services.Configure<MassTransitHostOptions>(options => options.WaitUntilStarted = true);
        services.AddMassTransit(bus =>
        {
            bus.AddConsumer<ProjectionConsumer>();
            bus.UsingRabbitMq((context, rabbitMq) =>
            {
                rabbitMq.Host(
                    Required(configuration, "RabbitMq:Host"),
                    ushort.Parse(configuration["RabbitMq:Port"] ?? "5672", CultureInfo.InvariantCulture),
                    configuration["RabbitMq:VirtualHost"] ?? "/",
                    host =>
                    {
                        host.Username(Required(configuration, "RabbitMq:Username"));
                        host.Password(Required(configuration, "RabbitMq:Password"));
                    });

                rabbitMq.ReceiveEndpoint("shubcord-worker", endpoint =>
                {
                    endpoint.UseMessageRetry(retry =>
                    {
                        retry.Ignore<NotSupportedException>();
                        retry.Intervals(TimeSpan.FromMilliseconds(200), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3));
                    });
                    endpoint.ConfigureConsumer<ProjectionConsumer>(context);
                });
            });
        });

        return services;
    }

    private static string Required(IConfiguration configuration, string key) =>
        configuration[key] ?? throw new InvalidOperationException($"Configuration value '{key}' is required.");
}
