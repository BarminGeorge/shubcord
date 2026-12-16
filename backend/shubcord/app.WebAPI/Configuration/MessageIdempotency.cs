using IdempotentAPI.Cache.DistributedCache.Extensions.DependencyInjection;
using IdempotentAPI.Core;
using IdempotentAPI.DistributedAccessLock.MadelsonDistributedLock.Extensions.DependencyInjection;
using IdempotentAPI.Extensions.DependencyInjection;
using Medallion.Threading;
using Medallion.Threading.Postgres;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace app.WebAPI.Configuration;

internal static class MessageIdempotency
{
    internal static void AddMessageIdempotency(this IServiceCollection services, IConfiguration configuration)
    {
        var connection = configuration.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException("Missing Postgres connection string.");
        services.AddDistributedPostgresCache(options =>
        {
            options.ConnectionString = connection;
            options.SchemaName = "public";
            options.TableName = "idempotency_cache";
            options.CreateIfNotExists = true;
            options.UseWAL = true;
        });
        services.AddSingleton<IDistributedLockProvider>(new PostgresDistributedSynchronizationProvider(connection));
        services.AddMadelsonDistributedAccessLock();
        services.AddIdempotentAPIUsingDistributedCache();
        services.AddIdempotentAPI(new IdempotencyOptions
        {
            HeaderKeyName = "Idempotency-Key",
            DistributedCacheKeysPrefix = "Shubcord_Idempotency_",
            ExpiresInMilliseconds = TimeSpan.FromDays(1).TotalMilliseconds,
            DistributedLockTimeoutMilli = 5000,
            CacheOnlySuccessResponses = true
        });
    }
}
