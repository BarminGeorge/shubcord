using app.Application.Abstractions.Repositories.Read;
using app.Application.Abstractions.Repositories.Write;
using app.Infrastructure.Messaging;
using app.Infrastructure.Observability;
using app.Infrastructure.Persistence;
using app.Infrastructure.Persistence.ReadModels;
using app.Infrastructure.Persistence.Repositories.Read;
using app.Infrastructure.Persistence.Repositories.Write;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace app.Infrastructure.Configuration;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddPersistence(configuration);
        services.AddMessaging(configuration);

        return services;
    }

    public static async Task MigrateDatabasesAsync(this IServiceProvider services, CancellationToken ct)
    {
        await services.GetRequiredService<AppDbContext>().Database.MigrateAsync(ct);
        await services.GetRequiredService<ReadModelDbContext>().Database.MigrateAsync(ct);
    }

    private static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Postgres");

        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException(
                "Connection string 'Postgres' is not configured.");

        services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));
        services.AddDbContext<ReadModelDbContext>(options =>
            ReadModelDbContext.ConfigureNpgsql(options, connectionString));

        services.AddScoped<DomainEventPublisher>();
        services.AddScoped<IntegrationEventEnricher>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddHostedService<ReadModelMigrationHostedService>();
        services.AddHostedService<AppMetricsReporter>();

        services.AddWriteRepositories();
        services.AddReadRepositories();

        return services;
    }

    private static IServiceCollection AddWriteRepositories(this IServiceCollection services)
    {
        services.AddScoped<IUserProfileRepository, UserProfileRepository>();
        services.AddScoped<IServerRepository, ServerRepository>();
        services.AddScoped<IServerMemberRepository, ServerMemberRepository>();
        services.AddScoped<IChannelRepository, ChannelRepository>();
        services.AddScoped<IInviteRepository, InviteRepository>();
        services.AddScoped<IMessageRepository, MessageRepository>();

        return services;
    }

    private static IServiceCollection AddReadRepositories(this IServiceCollection services)
    {
        services.AddScoped<IUserProfileReadRepository, UserProfileReadRepository>();
        services.AddScoped<IUserServerReadRepository, UserServerReadRepository>();
        services.AddScoped<IServerChannelReadRepository, ServerChannelReadRepository>();
        services.AddScoped<IServerMemberReadRepository, ServerMemberReadRepository>();
        services.AddScoped<IChannelMessageReadRepository, ChannelMessageReadRepository>();
        services.AddScoped<IServerInviteReadRepository, ServerInviteReadRepository>();
        services.AddScoped<IServerJournalReadRepository, ServerJournalReadRepository>();

        return services;
    }
}
