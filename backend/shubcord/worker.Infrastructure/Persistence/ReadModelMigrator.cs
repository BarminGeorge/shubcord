using System.Reflection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace worker.Infrastructure.Persistence;

internal sealed class ReadModelMigrator(NpgsqlDataSource dataSource, ILogger<ReadModelMigrator> logger)
{
    private const string ResourcePrefix = "worker.Infrastructure.Persistence.Migrations.";
    private const long LockKey = 31744023;

    private const string AcquireLockSql = "SELECT pg_advisory_xact_lock(@key);";

    private const string CreateSchemaSql = "CREATE SCHEMA IF NOT EXISTS read_model;";

    private const string CreateHistorySql = """
        CREATE TABLE IF NOT EXISTS read_model.__worker_migrations_history (
            migration_id text PRIMARY KEY,
            applied_at timestamptz NOT NULL DEFAULT now()
        );
        """;

    private const string ReadHistorySql =
        "SELECT migration_id FROM read_model.__worker_migrations_history;";

    private const string RecordHistorySql =
        "INSERT INTO read_model.__worker_migrations_history (migration_id) VALUES (@id);";

    public async Task ApplyAsync(CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        await ExecuteAsync(connection, transaction, AcquireLockSql, ct, ("key", LockKey));
        await ExecuteAsync(connection, transaction, CreateSchemaSql, ct);
        await ExecuteAsync(connection, transaction, CreateHistorySql, ct);

        var applied = await ReadAppliedIdsAsync(connection, transaction, ct);
        var appliedCount = 0;

        foreach (var migration in LoadMigrations())
        {
            if (applied.Contains(migration.Id))
                continue;

            logger.LogInformation("Applying read model migration {MigrationId}.", migration.Id);
            await ExecuteAsync(connection, transaction, migration.Sql, ct);
            await ExecuteAsync(connection, transaction, RecordHistorySql, ct, ("id", migration.Id));
            appliedCount++;
        }

        await transaction.CommitAsync(ct);

        if (appliedCount > 0)
            logger.LogInformation("Applied {MigrationCount} read model migrations.", appliedCount);
    }

    private static IReadOnlyList<Migration> LoadMigrations()
    {
        var assembly = typeof(ReadModelMigrator).Assembly;

        return assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(ResourcePrefix, StringComparison.Ordinal)
                && name.EndsWith(".sql", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .Select(name => new Migration(GetMigrationId(name), ReadResource(assembly, name)))
            .ToArray();
    }

    private static string GetMigrationId(string resourceName) =>
        resourceName[ResourcePrefix.Length..^".sql".Length];

    private static string ReadResource(Assembly assembly, string resourceName)
    {
        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Migration resource '{resourceName}' was not found.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static async Task<HashSet<string>> ReadAppliedIdsAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(ReadHistorySql, connection, transaction);
        await using var reader = await command.ExecuteReaderAsync(ct);

        var applied = new HashSet<string>(StringComparer.Ordinal);
        while (await reader.ReadAsync(ct))
            applied.Add(reader.GetString(0));

        return applied;
    }

    private static async Task ExecuteAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string sql,
        CancellationToken ct,
        params (string Name, object Value)[] parameters)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value);

        await command.ExecuteNonQueryAsync(ct);
    }

    private sealed record Migration(string Id, string Sql);
}
