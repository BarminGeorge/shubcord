using Microsoft.Extensions.Logging;
using Npgsql;

namespace worker.Infrastructure.Persistence;

internal sealed class ReadModelMigrator(NpgsqlDataSource dataSource, ILogger<ReadModelMigrator> logger)
{
    private const string ResourcePrefix = "worker.Infrastructure.Persistence.Migrations.";

    public async Task ApplyAsync(CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await using var bootstrap = new NpgsqlCommand("""
            SELECT pg_advisory_xact_lock(31744023);
            CREATE TABLE IF NOT EXISTS read_model.__worker_migrations_history (
                migration_id text PRIMARY KEY,
                applied_at timestamptz NOT NULL DEFAULT now()
            );
            """, connection, transaction);
        await bootstrap.ExecuteNonQueryAsync(ct);

        var assembly = typeof(ReadModelMigrator).Assembly;
        var migrations = assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(ResourcePrefix, StringComparison.Ordinal) && name.EndsWith(".sql", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);

        var appliedCount = 0;
        foreach (var resourceName in migrations)
        {
            var id = resourceName[ResourcePrefix.Length..^".sql".Length];
            await using var applied = new NpgsqlCommand("""
                SELECT EXISTS (SELECT 1 FROM read_model.__worker_migrations_history WHERE migration_id = @id);
                """, connection, transaction);
            applied.Parameters.AddWithValue("id", id);
            if (await applied.ExecuteScalarAsync(ct) is true)
                continue;

            logger.LogInformation("Applying read model migration {MigrationId}.", id);
            await using var resource = assembly.GetManifestResourceStream(resourceName)!;
            using var reader = new StreamReader(resource);
            await using var migration = new NpgsqlCommand(await reader.ReadToEndAsync(ct), connection, transaction);
            await migration.ExecuteNonQueryAsync(ct);

            await using var record = new NpgsqlCommand("""
                INSERT INTO read_model.__worker_migrations_history (migration_id) VALUES (@id);
                """, connection, transaction);
            record.Parameters.AddWithValue("id", id);
            await record.ExecuteNonQueryAsync(ct);
            appliedCount++;
        }

        await transaction.CommitAsync(ct);
        if (appliedCount > 0)
            logger.LogInformation("Applied {MigrationCount} read model migrations.", appliedCount);
    }
}
