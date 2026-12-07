using Npgsql;

namespace app.Infrastructure.Tests;

internal static class ReadModelTestSchema
{
    public static async Task CreateAsync(string connectionString)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("""
            CREATE SCHEMA IF NOT EXISTS read_model;

            DO $migration$
            BEGIN
                IF NOT EXISTS (
                    SELECT 1
                    FROM pg_type type
                    JOIN pg_namespace namespace ON namespace.oid = type.typnamespace
                    WHERE namespace.nspname = 'read_model' AND type.typname = 'server_event_type'
                ) THEN
                    CREATE TYPE read_model.server_event_type AS ENUM (
                        'unknown',
                        'server_created',
                        'channel_created',
                        'invite_created',
                        'member_joined',
                        'member_left',
                        'message_edited',
                        'message_deleted'
                    );
                END IF;
            END;
            $migration$;

            CREATE TABLE IF NOT EXISTS read_model.server_channel (
                channel_id uuid PRIMARY KEY,
                server_id uuid NOT NULL,
                channel_name varchar(100),
                created_at timestamptz,
                total_count bigint NOT NULL,
                active_count bigint NOT NULL
            );

            CREATE TABLE IF NOT EXISTS read_model.server_journal_entry (
                event_id uuid PRIMARY KEY,
                server_id uuid NOT NULL,
                occurred_at timestamptz NOT NULL,
                type read_model.server_event_type NOT NULL,
                actor_id uuid NOT NULL,
                actor_display_name varchar(64),
                channel_id uuid,
                channel_name varchar(100),
                payload jsonb NOT NULL
            );
            """, connection);
        await command.ExecuteNonQueryAsync();
    }
}
