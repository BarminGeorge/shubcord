using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace app.Infrastructure.Persistence.ReadModels;

internal sealed class ReadModelMigrationHostedService(
    IServiceScopeFactory scopeFactory,
    IHostEnvironment environment,
    ILogger<ReadModelMigrationHostedService> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken ct)
    {
        if (!environment.IsDevelopment())
            return;

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var appDbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await appDbContext.Database.MigrateAsync(ct);

            var readModelDbContext = scope.ServiceProvider.GetRequiredService<ReadModelDbContext>();
            await readModelDbContext.Database.MigrateAsync(ct);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not apply database migrations on startup.");
        }
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
}
