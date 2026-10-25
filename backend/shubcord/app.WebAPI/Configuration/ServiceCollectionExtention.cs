using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace app.WebAPI.Configuration;

public static class ServiceCollectionExtensions
{
    public static void AddWeb(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddControllers().AddApplicationPart(typeof(ServiceCollectionExtensions).Assembly);
        services.AddEndpointsApiExplorer();

        services.AddHealthChecks();
        
        services.AddSwaggerGen();
    }
}