using realtime.Host.Configuration;

namespace realtime.Host;

public partial class Program
{
    public static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.AddObservability();
        builder.Services.AddRealtime();

        var app = builder.Build();
        app.UseRealtime();
        await app.RunAsync();
    }
}
