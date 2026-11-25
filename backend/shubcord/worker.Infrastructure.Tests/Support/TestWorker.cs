using app.Infrastructure.Configuration;
using Microsoft.Extensions.DependencyInjection;
using worker.Infrastructure;

namespace worker.Infrastructure.Tests;

internal sealed class TestWorker : IAsyncDisposable
{
    private readonly ServiceProvider app;

    private TestWorker(ServiceProvider app, ServiceProvider services)
    {
        this.app = app;
        Services = services;
    }

    public ServiceProvider Services { get; }

    public static async Task<TestWorker> CreateAsync(string connectionString)
    {
        var configuration = TestConfiguration.Create(connectionString);

        var app = new ServiceCollection().AddInfrastructure(configuration).BuildServiceProvider();
        await using (var scope = app.CreateAsyncScope())
            await scope.ServiceProvider.MigrateDatabasesAsync(CancellationToken.None);

        var services = new ServiceCollection().AddWorker(configuration).BuildServiceProvider();
        await services.MigrateReadModelAsync(CancellationToken.None);

        return new TestWorker(app, services);
    }

    public async ValueTask DisposeAsync()
    {
        await Services.DisposeAsync();
        await app.DisposeAsync();
    }
}
