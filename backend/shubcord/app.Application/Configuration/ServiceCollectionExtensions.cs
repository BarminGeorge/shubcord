using app.Application.Abstractions;
using app.Application.Abstractions.Commands;
using app.Application.Abstractions.Queries;
using app.Application.Commands;
using app.Application.Queries;
using app.Application.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace app.Application.Configuration;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);

        services.AddScoped<IAccessService, AccessService>();

        services.AddScoped<IServerCommands, ServerCommands>();
        services.AddScoped<IChannelCommands, ChannelCommands>();
        services.AddScoped<IMessageCommands, MessageCommands>();
        services.AddScoped<IInviteCommands, InviteCommands>();
        services.AddScoped<IUserProfileCommands, UserProfileCommands>();

        services.AddScoped<IServerQueries, ServerQueries>();
        services.AddScoped<IChannelQueries, ChannelQueries>();
        services.AddScoped<IMessageQueries, MessageQueries>();
        services.AddScoped<IInviteQueries, InviteQueries>();
        services.AddScoped<IUserProfileQueries, UserProfileQueries>();

        services.AddScoped<IInternalApiService, InternalApiService>();

        return services;
    }
}
