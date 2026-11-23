using app.Application.Configuration;
using app.Infrastructure.Configuration;
using app.WebAPI.Configuration;

namespace app.Host;

public sealed class Program
{
    private Program()
    {
    }

    public static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        ConfigureServices(builder.Services, builder.Configuration);

        var app = builder.Build();
        ConfigureApp(app);

        await app.RunAsync();
    }

    private static void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddInfrastructure(configuration);
        services.AddApplication();
        services.AddWeb(configuration);
    }

    private static void ConfigureApp(WebApplication app)
    {
        app.UseWeb();

        if (app.Environment.IsDevelopment())
            app.UseWebDevelopment();
    }
}
