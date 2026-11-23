using app.Infrastructure.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NUnit.Framework;
using Testcontainers.PostgreSql;
using worker.Application.Projections;

namespace worker.Infrastructure.Tests;

[TestFixture]
public class ProjectionTests
{
    [Test]
    public async Task DeleteArrivesFirstAndIsRedelivered_CountsTombstoneOnce()
    {
        await using var postgres = new PostgreSqlBuilder("postgres:16-alpine").Build();
        await postgres.StartAsync();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Postgres"] = postgres.GetConnectionString()
            })
            .Build();

        await using var app = new ServiceCollection().AddInfrastructure(configuration).BuildServiceProvider();
        await using var migrationScope = app.CreateAsyncScope();
        await migrationScope.ServiceProvider.MigrateDatabasesAsync(CancellationToken.None);

        await using var worker = new ServiceCollection().AddWorker(configuration).BuildServiceProvider();
        await using var firstScope = worker.CreateAsyncScope();
        await using var secondScope = worker.CreateAsyncScope();
        var firstWorker = firstScope.ServiceProvider.GetRequiredService<UpdateReadModel>();
        var secondWorker = secondScope.ServiceProvider.GetRequiredService<UpdateReadModel>();

        var now = new DateTimeOffset(2026, 11, 23, 12, 0, 0, TimeSpan.Zero);
        var created = new MessageProjection(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Owner", "Hello", now, null, null, 1);
        var deleted = created with { Body = null, DeletedAt = now.AddMinutes(1), Revision = 3 };
        var journal = new JournalEntry(
            Guid.NewGuid(), created.ServerId, deleted.DeletedAt.Value, JournalEventType.MessageDeleted,
            created.AuthorId, "Owner", created.ChannelId, "general", new { messageId = created.Id, revision = 3 });

        await Task.WhenAll(
            firstWorker.MessageChangedAsync(deleted, journal, CancellationToken.None),
            secondWorker.MessageChangedAsync(deleted, journal, CancellationToken.None));
        await firstWorker.MessageChangedAsync(created, null, CancellationToken.None);

        var dataSource = worker.GetRequiredService<NpgsqlDataSource>();
        await using var command = dataSource.CreateCommand("""
            SELECT message.revision, message.body IS NULL, channel.total_count, channel.active_count,
                (SELECT count(*) FROM read_model.server_journal_entry WHERE event_id = @event)
            FROM read_model.channel_message AS message
            JOIN read_model.server_channel AS channel ON channel.channel_id = message.channel_id
            WHERE message.message_id = @message;
            """);
        command.Parameters.AddWithValue("message", created.Id);
        command.Parameters.AddWithValue("event", journal.EventId);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.That(await reader.ReadAsync(), Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(reader.GetInt32(0), Is.EqualTo(3));
            Assert.That(reader.GetBoolean(1), Is.True);
            Assert.That(reader.GetInt64(2), Is.EqualTo(1));
            Assert.That(reader.GetInt64(3), Is.Zero);
            Assert.That(reader.GetInt64(4), Is.EqualTo(1));
        });
    }
}
