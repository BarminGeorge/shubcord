using System.Globalization;
using app.Application.Contracts.Events;
using MassTransit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using worker.Application.Projections;
using worker.Infrastructure.Messaging;
using worker.Infrastructure.Observability;
using worker.Infrastructure.Persistence;

namespace worker.Infrastructure;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddWorker(
        this IServiceCollection services, IConfiguration configuration, bool deployTopologyOnly = false)
    {
        services.AddLogging();
        services.AddWorkerPersistence(configuration);
        services.AddWorkerMessaging(configuration, deployTopologyOnly);
        if (!deployTopologyOnly && bool.Parse(configuration["Features:ReconcileCounters"] ?? "true"))
        {
            services.AddSingleton<CounterJob>();
            services.AddHostedService<CounterReconciliationService>();
        }

        return services;
    }

    public static Task MigrateReadModelAsync(this IServiceProvider services, CancellationToken ct) =>
        services.GetRequiredService<ReadModelMigrator>().ApplyAsync(ct);

    public static async Task PrepareWorkerDeploymentAsync(this IServiceProvider services, CancellationToken ct)
    {
        await services.GetRequiredService<IBusControl>().DeployAsync(ct);
        await services.MigrateReadModelAsync(ct);
    }

    private static IServiceCollection AddWorkerPersistence(
        this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Postgres");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("Connection string 'Postgres' is not configured.");

        services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
        services.AddSingleton<ReadModelMigrator>();
        services.AddScoped<IProjectionStore, PostgresProjectionStore>();
        services.AddScoped<UpdateReadModel>();
        services.AddHealthChecks().AddCheck<ReadModelHealthCheck>("read-model");

        return services;
    }

    private static IServiceCollection AddWorkerMessaging(
        this IServiceCollection services, IConfiguration configuration, bool deployTopologyOnly)
    {
        var rabbitMq = ReadRabbitMqSettings(configuration);
        var delayedRedelivery = ReadDelayedRedeliveryEnabled(configuration);

        services.Configure<MassTransitHostOptions>(options => options.WaitUntilStarted = true);
        services.AddMassTransit(bus =>
        {
            bus.AddConsumer<ProjectionConsumer>();
            bus.AddReceiveObserver<WorkerMetricsObserver>();
            bus.UsingRabbitMq((context, rabbitMqBus) =>
            {
                rabbitMqBus.DeployTopologyOnly = deployTopologyOnly;
                rabbitMqBus.Host(
                    rabbitMq.Host,
                    rabbitMq.Port,
                    rabbitMq.VirtualHost,
                    host =>
                    {
                        host.Username(rabbitMq.Username);
                        host.Password(rabbitMq.Password);
                    });

                if (delayedRedelivery)
                    rabbitMqBus.UseDelayedMessageScheduler();

                rabbitMqBus.ReceiveEndpoint(MessagingTopology.WorkerQueue, endpoint =>
                {
                    endpoint.ConfigureConsumeTopology = false;
                    foreach (var binding in MessagingTopology.Events.Where(binding => binding.Worker))
                        endpoint.Bind(binding.ExchangeName);

                    endpoint.UseMessageRetry(retry =>
                    {
                        retry.Ignore<NotSupportedException>();
                        retry.Intervals(
                            TimeSpan.FromMilliseconds(200),
                            TimeSpan.FromSeconds(1),
                            TimeSpan.FromSeconds(3),
                            TimeSpan.FromSeconds(5));
                    });

                    if (delayedRedelivery)
                        endpoint.UseDelayedRedelivery(redelivery =>
                        {
                            redelivery.Ignore<NotSupportedException>();
                            redelivery.Intervals(
                                TimeSpan.FromSeconds(15),
                                TimeSpan.FromSeconds(30),
                                TimeSpan.FromMinutes(1),
                                TimeSpan.FromMinutes(2));
                        });
                    endpoint.ConfigureConsumer<ProjectionConsumer>(context);
                });
            });
        });

        services.AddHealthChecks().AddCheck<BusHealthCheck>("rabbitmq");

        return services;
    }

    internal static RabbitMqSettings ReadRabbitMqSettings(IConfiguration configuration) => new(
        Required(configuration, "RabbitMq:Host"),
        ReadPort(configuration),
        configuration["RabbitMq:VirtualHost"] ?? "/",
        Required(configuration, "RabbitMq:Username"),
        Required(configuration, "RabbitMq:Password"));

    private static bool ReadDelayedRedeliveryEnabled(IConfiguration configuration) =>
        bool.TryParse(configuration["RabbitMq:DelayedRedelivery"], out var enabled) && enabled;

    private static ushort ReadPort(IConfiguration configuration)
    {
        var value = configuration["RabbitMq:Port"];
        if (string.IsNullOrWhiteSpace(value))
            return 5672;

        if (!ushort.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var port))
            throw new InvalidOperationException($"Configuration value 'RabbitMq:Port' is not a valid port: '{value}'.");

        return port;
    }

    private static string Required(IConfiguration configuration, string key) =>
        configuration[key] ?? throw new InvalidOperationException($"Configuration value '{key}' is required.");
}

internal sealed record RabbitMqSettings(
    string Host,
    ushort Port,
    string VirtualHost,
    string Username,
    string Password);
