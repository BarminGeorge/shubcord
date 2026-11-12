using app.Application.Abstractions;
using app.Application.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace app.Application.Configuration;

public static class ServiceCollectionExtensions
{
    public static void AddApplication(
        this IServiceCollection services,
        IConfiguration? configuration = null)
    {
        if (configuration is null)
            services.AddOptions<InviteOptions>();
        else
            services.Configure<InviteOptions>(configuration.GetSection(InviteOptions.SectionName));

        services.AddScoped<IUserProfileService, UserProfileService>();
        services.AddScoped<IServerService, ServerService>();
        services.AddScoped<IChannelService, ChannelService>();
        services.AddScoped<IInviteService, InviteService>();
        services.AddScoped<IMessageService, MessageService>();
        services.AddScoped<IInternalApiService, InternalApiService>();
    }
}
