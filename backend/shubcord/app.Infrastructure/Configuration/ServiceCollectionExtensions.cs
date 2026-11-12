using app.Application.Abstractions;
using app.Domain.Repositories;
using app.Infrastructure.Persistence;
using app.Infrastructure.Persistence.Repositories;
using app.Infrastructure.Time;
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
        services.AddDbContext<AppDbContext>(options =>
        {
            var connectionString = configuration.GetConnectionString("Postgres");

            if (string.IsNullOrWhiteSpace(connectionString))
                throw new InvalidOperationException(
                    "Connection string 'Postgres' is not configured.");

            options.UseNpgsql(connectionString);
        });

        services.AddSingleton<IClock, SystemClock>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IUserProfileRepository, UserProfileRepository>();
        services.AddScoped<IServerRepository, ServerRepository>();
        services.AddScoped<IServerMemberRepository, ServerMemberRepository>();
        services.AddScoped<IChannelRepository, ChannelRepository>();
        services.AddScoped<IInviteRepository, InviteRepository>();
        services.AddScoped<IMessageRepository, MessageRepository>();

        return services;
    }
}
