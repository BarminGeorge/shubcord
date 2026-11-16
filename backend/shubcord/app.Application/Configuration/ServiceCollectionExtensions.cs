using app.Application.Abstractions;
using app.Application.Abstractions.Services;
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
        services.AddScoped<IUserProfileService, UserProfileService>();
        services.AddScoped<IServerService, ServerService>();
        services.AddScoped<IChannelService, ChannelService>();
        services.AddScoped<IInviteService, InviteService>();
        services.AddScoped<IMessageService, MessageService>();
        services.AddScoped<IInternalApiService, InternalApiService>();

        return services;
    }
}
