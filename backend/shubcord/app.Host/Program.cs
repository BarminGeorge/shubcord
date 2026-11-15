using app.Domain.Configuration;
using app.Infrastructure.Configuration;
using app.WebAPI.Configuration;

namespace app.Host;

public static class Program
{
    public static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Services.ConfigureServices(builder.Configuration);

        var app = builder.Build();
        app.ConfigureApp();

        await app.RunAsync();
    }

    private static void ConfigureServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDomain();
        services.AddInfrastructure(configuration);
        // Application services will be wired up in Host alongside repository implementations in SHU-30/SHU-33.
        services.AddWeb(configuration);
    }

    private static void ConfigureApp(this WebApplication app)
    {
        app.UseWeb();

        if (app.Environment.IsDevelopment())
            app.UseWebDevelopment();
    }
}
