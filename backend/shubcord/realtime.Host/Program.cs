using realtime.Host.Configuration;

namespace realtime.Host;

public partial class Program
{
    public static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        await using var app = Build(builder);
        await app.RunAsync();
    }

    internal static WebApplication Build(WebApplicationBuilder builder)
    {
        builder.AddObservability();
        builder.Services.AddRealtime(builder.Configuration);

        var app = builder.Build();
        app.UseRealtime();
        return app;
    }
}
