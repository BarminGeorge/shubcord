using app.Infrastructure.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using worker.Infrastructure;

namespace worker.Infrastructure.Tests;

[TestFixture]
public class MigrationTests
{
    [Test]
    public async Task ApplyAsync_CreatesProjectionsAndIsIdempotent()
    {
        var connectionString = await PostgresDatabases.CreateAsync("worker_migrations");
        var configuration = TestConfiguration.Create(connectionString);
        await ApplyAppMigrationsAsync(configuration);

        await using (var appDataSource = NpgsqlDataSource.Create(connectionString))
        await using (var command = appDataSource.CreateCommand("SELECT to_regclass('read_model.server_channel') IS NULL;"))
            Assert.That(await command.ExecuteScalarAsync(), Is.True);

        await using var worker = new ServiceCollection().AddWorker(configuration).BuildServiceProvider();
        await worker.MigrateReadModelAsync(CancellationToken.None);
        await worker.MigrateReadModelAsync(CancellationToken.None);

        var dataSource = worker.GetRequiredService<NpgsqlDataSource>();
        foreach (var relation in new[]
                 {
                     "user_server",
                     "server_channel",
                     "server_member_view",
                     "membership_state",
                     "channel_message",
                     "server_invite",
                     "message_state",
                     "server_journal_entry",
                     "__worker_migrations_history"
                 })
        {
            await using var command = dataSource.CreateCommand("SELECT to_regclass(@relation) IS NOT NULL;");
            command.Parameters.AddWithValue("relation", $"read_model.{relation}");
            Assert.That(await command.ExecuteScalarAsync(), Is.EqualTo(true), relation);
        }

        await using var history = dataSource.CreateCommand("""
            SELECT count(*) FROM read_model.__worker_migrations_history
            WHERE migration_id = '20261123000000_AddWorkerProjections';
            """);
        Assert.That(await history.ExecuteScalarAsync(), Is.EqualTo(1L));
    }

    [Test]
    public async Task ApplyAsync_AdoptsLegacyTablesCreatedByApp()
    {
        var connectionString = await PostgresDatabases.CreateAsync("worker_legacy");
        var configuration = TestConfiguration.Create(connectionString);
        await ApplyAppMigrationsAsync(configuration);

        var server = Guid.NewGuid();
        var channel = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var journalEvent = Guid.NewGuid();
        var occurredAt = new DateTimeOffset(2026, 11, 23, 12, 0, 0, TimeSpan.Zero);

        await PostgresDatabases.ExecuteAsync(connectionString, $"""
            CREATE SCHEMA read_model;
            CREATE TYPE read_model.server_event_type AS ENUM (
                'unknown', 'server_created', 'channel_created', 'invite_created',
                'member_joined', 'member_left', 'message_edited', 'message_deleted'
            );
            CREATE TABLE read_model.channel_message_counter (
                channel_id uuid PRIMARY KEY,
                server_id uuid NOT NULL,
                total_count bigint NOT NULL,
                active_count bigint NOT NULL
            );
            CREATE TABLE read_model.server_event (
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
            INSERT INTO read_model.channel_message_counter (channel_id, server_id, total_count, active_count)
            VALUES ('{channel}', '{server}', 7, 5);
            INSERT INTO read_model.server_event
                (event_id, server_id, occurred_at, type, actor_id, actor_display_name, channel_id, channel_name, payload)
            VALUES
                ('{journalEvent}', '{server}', '{occurredAt:O}', 'channel_created', '{actor}', 'Actor', '{channel}', 'general', jsonb_build_object('name', 'general'));
            """);

        await using var worker = new ServiceCollection().AddWorker(configuration).BuildServiceProvider();
        await worker.MigrateReadModelAsync(CancellationToken.None);

        var dataSource = worker.GetRequiredService<NpgsqlDataSource>();
        await AssertRelationKindAsync(dataSource, "server_channel", 'r');
        await AssertRelationKindAsync(dataSource, "server_journal_entry", 'r');
        await AssertRelationKindAsync(dataSource, "channel_message_counter", 'v');
        await AssertRelationKindAsync(dataSource, "server_event", 'v');

        var channelCounters = await ScalarAsync(
            dataSource, "SELECT (total_count, active_count)::text FROM read_model.server_channel WHERE channel_id = @id;", channel);
        var legacyChannelCounters = await ScalarAsync(
            dataSource, "SELECT (total_count, active_count)::text FROM read_model.channel_message_counter WHERE channel_id = @id;", channel);
        var journalType = await ScalarAsync(
            dataSource, "SELECT type::text FROM read_model.server_journal_entry WHERE event_id = @id;", journalEvent);
        var legacyJournalType = await ScalarAsync(
            dataSource, "SELECT type::text FROM read_model.server_event WHERE event_id = @id;", journalEvent);

        Assert.Multiple(() =>
        {
            Assert.That(channelCounters, Is.EqualTo("(7,5)"));
            Assert.That(legacyChannelCounters, Is.EqualTo("(7,5)"));
            Assert.That(journalType, Is.EqualTo("channel_created"));
            Assert.That(legacyJournalType, Is.EqualTo("channel_created"));
        });

        await using var history = dataSource.CreateCommand("""
            SELECT count(*) FROM read_model.__worker_migrations_history
            WHERE migration_id = '20261123000000_AddWorkerProjections';
            """);
        Assert.That(await history.ExecuteScalarAsync(), Is.EqualTo(1L));
    }

    private static async Task<object?> ScalarAsync(NpgsqlDataSource dataSource, string sql, Guid id)
    {
        await using var command = dataSource.CreateCommand(sql);
        command.Parameters.AddWithValue("id", id);
        return await command.ExecuteScalarAsync();
    }

    private static async Task ApplyAppMigrationsAsync(Microsoft.Extensions.Configuration.IConfiguration configuration)
    {
        await using var app = new ServiceCollection().AddInfrastructure(configuration).BuildServiceProvider();
        await using var scope = app.CreateAsyncScope();
        await scope.ServiceProvider.MigrateDatabasesAsync(CancellationToken.None);
    }

    private static async Task AssertRelationKindAsync(NpgsqlDataSource dataSource, string relation, char kind)
    {
        await using var command = dataSource.CreateCommand("""
            SELECT relation.relkind
            FROM pg_class relation
            JOIN pg_namespace namespace ON namespace.oid = relation.relnamespace
            WHERE namespace.nspname = 'read_model' AND relation.relname = @relation;
            """);
        command.Parameters.AddWithValue("relation", relation);
        Assert.That(await command.ExecuteScalarAsync(), Is.EqualTo(kind), relation);
    }
}
