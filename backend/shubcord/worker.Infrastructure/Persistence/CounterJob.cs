using Npgsql;

namespace worker.Infrastructure.Persistence;

internal sealed class CounterJob(NpgsqlDataSource database)
{
    internal async Task<Guid?> TryClaimAsync(CancellationToken ct)
    {
        await using var claim = database.CreateCommand("""
            UPDATE read_model.jobs
            SET status = 'running', attempts = attempts + 1, last_updated = now(),
                lease_id = @token, lease_until = now() + interval '2 minutes'
            WHERE name = 'reconcile-counters' AND next_run <= now()
                AND (lease_until IS NULL OR lease_until <= now())
            RETURNING lease_id;
            """);
        claim.Parameters.AddWithValue("token", Guid.NewGuid());
        return (Guid?)await claim.ExecuteScalarAsync(ct);
    }

    internal async Task<bool> ReconcileAsync(Guid token, CancellationToken ct)
    {
        await using var connection = await database.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        // Skip counters changed by a consumer after the statement snapshot.
        // A stale lease must roll back both the repair and the completion.
        await using var repair = new NpgsqlCommand("""
            WITH counts AS MATERIALIZED (
                SELECT c.channel_id, c.total_count, c.active_count,
                    count(m.message_id) AS total,
                    count(m.message_id) FILTER (WHERE NOT m.is_deleted) AS active
                FROM read_model.server_channel c
                LEFT JOIN read_model.message_state m ON m.channel_id = c.channel_id
                GROUP BY c.channel_id
            )
            UPDATE read_model.server_channel c
            SET total_count = s.total, active_count = s.active
            FROM counts s
            WHERE c.channel_id = s.channel_id
                AND (c.total_count, c.active_count) = (s.total_count, s.active_count)
                AND (s.total_count, s.active_count) <> (s.total, s.active);
            """, connection, transaction);
        await repair.ExecuteNonQueryAsync(ct);

        await using var finish = new NpgsqlCommand("""
            UPDATE read_model.jobs
            SET status = 'succeeded', last_updated = clock_timestamp(),
                next_run = clock_timestamp() + interval '15 minutes', lease_id = NULL, lease_until = NULL
            WHERE name = 'reconcile-counters' AND lease_id = @token AND lease_until > clock_timestamp();
            """, connection, transaction);
        finish.Parameters.AddWithValue("token", token);
        if (await finish.ExecuteNonQueryAsync(ct) == 0)
            return false;

        await transaction.CommitAsync(ct);
        return true;
    }

    internal async Task FailAsync(Guid token, CancellationToken ct)
    {
        await using var fail = database.CreateCommand("""
            UPDATE read_model.jobs
            SET status = 'failed', last_updated = now(), next_run = now() + interval '1 minute',
                lease_id = NULL, lease_until = NULL
            WHERE name = 'reconcile-counters' AND lease_id = @token AND lease_until > now();
            """);
        fail.Parameters.AddWithValue("token", token);
        await fail.ExecuteNonQueryAsync(ct);
    }
}
