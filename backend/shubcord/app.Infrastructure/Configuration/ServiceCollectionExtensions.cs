using app.Application.Abstractions;
using app.Application.Abstractions.Repositories.Read;
using app.Application.Abstractions.Repositories.Write;
using app.Infrastructure.Messaging;
using app.Infrastructure.Persistence;
using app.Infrastructure.Persistence.ReadModels;
using app.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace app.Infrastructure.Configuration;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Postgres");

        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException(
                "Connection string 'Postgres' is not configured.");

        services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));
        services.AddDbContext<ReadModelDbContext>(options => options.UseNpgsql(connectionString));

        services.AddMessaging(configuration);

        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        // Write repositories
        services.AddScoped<IUserProfileRepository, UserProfileRepository>();
        services.AddScoped<IServerRepository, ServerRepository>();
        services.AddScoped<IServerMemberRepository, ServerMemberRepository>();
        services.AddScoped<IChannelRepository, ChannelRepository>();
        services.AddScoped<IInviteRepository, InviteRepository>();
        services.AddScoped<IMessageRepository, MessageRepository>();

        // Read repositories
        services.AddScoped<IUserProfileReadRepository, UserProfileReadRepository>();
        services.AddScoped<IUserServerReadRepository, UserServerReadRepository>();
        services.AddScoped<IServerChannelReadRepository, ServerChannelReadRepository>();
        services.AddScoped<IServerMemberReadRepository, ServerMemberReadRepository>();
        services.AddScoped<IChannelMessageReadRepository, ChannelMessageReadRepository>();
        services.AddScoped<IServerInviteReadRepository, ServerInviteReadRepository>();
        services.AddScoped<IServerJournalReadRepository, ServerJournalReadRepository>();
        services.AddScoped<IServerEventRepository, ServerEventRepository>();
        services.AddScoped<IChannelMessageCounterRepository, ChannelMessageCounterRepository>();

        return services;
    }
}
