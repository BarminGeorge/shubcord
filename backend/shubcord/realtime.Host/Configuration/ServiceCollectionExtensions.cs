using realtime.Host.Health;

namespace realtime.Host.Configuration;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddRealtime(this IServiceCollection services)
    {
        services.AddSignalR(options =>
        {
            options.KeepAliveInterval = TimeSpan.FromSeconds(15);
            options.ClientTimeoutInterval = TimeSpan.FromSeconds(30);
            options.EnableDetailedErrors = false;
        });
        services.AddMemoryCache();
        services.AddHealthChecks()
            .AddCheck<ImplementationReadinessCheck>("implementation", tags: ["ready"]);
        return services;
    }
}
