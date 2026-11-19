using app.Application.Configuration;
using app.Domain.Configuration;
using app.Infrastructure.Configuration;
using app.Infrastructure.Persistence;
using app.WebAPI.Configuration;
using Microsoft.EntityFrameworkCore;

namespace app.Host;

public static class Program
{
    public static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Services.ConfigureServices(builder.Configuration);

        var app = builder.Build();
        app.ConfigureApp();

        if (app.Environment.IsDevelopment())
        {
            try
            {
                using var scope = app.Services.CreateScope();
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                await dbContext.Database.MigrateAsync();
            }
            catch (Exception ex)
            {
                app.Logger.LogWarning(ex, "Could not apply database migrations on startup.");
            }
        }

        await app.RunAsync();
    }

    private static void ConfigureServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDomain();
        services.AddInfrastructure(configuration);
        services.AddApplication();
        services.AddWeb(configuration);
    }

    private static void ConfigureApp(this WebApplication app)
    {
        app.UseWeb();

        if (app.Environment.IsDevelopment())
            app.UseWebDevelopment();
    }
}
