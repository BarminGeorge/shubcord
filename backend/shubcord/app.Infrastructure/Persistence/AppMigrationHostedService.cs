using app.Infrastructure.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace app.Infrastructure.Persistence;

internal sealed class AppMigrationHostedService(
    IServiceScopeFactory scopeFactory,
    IHostEnvironment environment,
    ILogger<AppMigrationHostedService> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken ct)
    {
        if (!environment.IsDevelopment())
            return;

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            await scope.ServiceProvider.MigrateDatabasesAsync(ct);
            logger.LogInformation("Database migrations applied on startup.");
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not apply database migrations on startup.");
        }
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
}
