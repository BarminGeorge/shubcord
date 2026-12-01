using System.Globalization;
using app.Application.Contracts.Events;
using MassTransit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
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
        var connectionString = configuration.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException("Connection string 'Postgres' is not configured.");
        services.AddLogging();
        services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
        services.AddSingleton<ReadModelMigrator>();
        services.AddScoped<IProjectionStore, PostgresProjectionStore>();
        services.AddScoped<UpdateReadModel>();
        services.AddHealthChecks().AddCheck<ReadModelHealthCheck>("read-model");

        services.Configure<MassTransitHostOptions>(options => options.WaitUntilStarted = true);
        services.AddMassTransit(bus =>
        {
            bus.AddConsumer<ProjectionConsumer>();
            bus.AddReceiveObserver<WorkerMetricsObserver>();
            bus.UsingRabbitMq((context, rabbitMq) =>
            {
                rabbitMq.DeployTopologyOnly = deployTopologyOnly;
                rabbitMq.Host(
                    Required(configuration, "RabbitMq:Host"),
                    ushort.Parse(configuration["RabbitMq:Port"] ?? "5672", CultureInfo.InvariantCulture),
                    configuration["RabbitMq:VirtualHost"] ?? "/",
                    host =>
                    {
                        host.Username(Required(configuration, "RabbitMq:Username"));
                        host.Password(Required(configuration, "RabbitMq:Password"));
                    });

                rabbitMq.ReceiveEndpoint(MessagingTopology.WorkerQueue, endpoint =>
                {
                    endpoint.ConfigureConsumeTopology = false;
                    foreach (var binding in MessagingTopology.Events.Where(binding => binding.Worker))
                        endpoint.Bind(binding.ExchangeName);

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

    public static Task MigrateReadModelAsync(this IServiceProvider services, CancellationToken ct) =>
        services.GetRequiredService<ReadModelMigrator>().ApplyAsync(ct);

    public static async Task PrepareWorkerDeploymentAsync(this IServiceProvider services, CancellationToken ct)
    {
        await services.GetRequiredService<IBusControl>().DeployAsync(ct);
        await services.MigrateReadModelAsync(ct);
    }

    private static string Required(IConfiguration configuration, string key) =>
        configuration[key] ?? throw new InvalidOperationException($"Configuration value '{key}' is required.");
}
