using app.Application.Contracts.Events;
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
    private static readonly DateTimeOffset Now = new(2026, 11, 23, 12, 0, 0, TimeSpan.Zero);
    private PostgreSqlContainer postgres = null!;
    private ServiceProvider worker = null!;

    [OneTimeSetUp]
    public async Task StartPostgresAsync()
    {
        postgres = new PostgreSqlBuilder("postgres:16-alpine").Build();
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

        worker = new ServiceCollection().AddWorker(configuration).BuildServiceProvider();
        await worker.MigrateReadModelAsync(CancellationToken.None);
        await worker.MigrateReadModelAsync(CancellationToken.None);
    }

    [OneTimeTearDown]
    public async Task StopPostgresAsync()
    {
        if (worker is not null)
            await worker.DisposeAsync();
        await postgres.DisposeAsync();
    }

    [Test]
    public async Task DeleteArrivesFirstAndIsRedelivered_CountsTombstoneOnce()
    {
        await using var firstScope = worker.CreateAsyncScope();
        await using var secondScope = worker.CreateAsyncScope();
        var firstWorker = firstScope.ServiceProvider.GetRequiredService<UpdateReadModel>();
        var secondWorker = secondScope.ServiceProvider.GetRequiredService<UpdateReadModel>();

        var author = Guid.NewGuid();
        var created = new MessageCreated(
            Guid.NewGuid(), 1, Now, author, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            author, "Hello", Now, null, null, 1);
        var deletedAt = Now.AddMinutes(1);
        var deleted = new MessageDeleted(
            Guid.NewGuid(), 1, deletedAt, author, created.MessageId, created.ServerId, created.ChannelId,
            Now, null, deletedAt, 3);

        await Task.WhenAll(
            firstWorker.MessageDeletedAsync(deleted, CancellationToken.None),
            secondWorker.MessageDeletedAsync(deleted, CancellationToken.None));
        await firstWorker.MessageCreatedAsync(created, CancellationToken.None);

        await using var command = CreateCommand("""
            SELECT message.revision, message.body IS NULL, channel.total_count, channel.active_count,
                (SELECT count(*) FROM read_model.server_journal_entry
                 WHERE event_id = @event AND (payload->>'revision')::integer = 3)
            FROM read_model.channel_message AS message
            JOIN read_model.server_channel AS channel ON channel.channel_id = message.channel_id
            WHERE message.message_id = @message;
            """);
        command.Parameters.AddWithValue("message", created.MessageId);
        command.Parameters.AddWithValue("event", deleted.EventId);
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

    [Test]
    public async Task OutOfOrderMembership_DoesNotRestoreOldJoinOrRemoveNewJoin()
    {
        await using var scope = worker.CreateAsyncScope();
        var projections = scope.ServiceProvider.GetRequiredService<UpdateReadModel>();
        var server = Guid.NewGuid();
        var user = Guid.NewGuid();
        var initialJoin = new MemberJoined(Guid.NewGuid(), 1, Now, user, server, "invite", Now);
        var left = new MemberLeft(Guid.NewGuid(), 1, Now.AddMinutes(1), user, server);
        var rejoinedAt = Now.AddMinutes(2);
        var rejoin = initialJoin with { EventId = Guid.NewGuid(), OccurredAt = rejoinedAt, JoinedAt = rejoinedAt };

        await projections.MemberLeftAsync(left, CancellationToken.None);
        await projections.MemberJoinedAsync(initialJoin, CancellationToken.None);

        await using var command = CreateCommand("""
            SELECT member.is_member,
                EXISTS (SELECT 1 FROM read_model.user_server WHERE user_id = @user AND server_id = @server),
                (SELECT joined_at FROM read_model.server_member_view WHERE user_id = @user AND server_id = @server),
                (SELECT count(*) FROM read_model.server_journal_entry WHERE event_id = @left)
            FROM read_model.membership_state AS member WHERE member.user_id = @user AND member.server_id = @server;
            """);
        command.Parameters.AddWithValue("server", server);
        command.Parameters.AddWithValue("user", user);
        command.Parameters.AddWithValue("left", left.EventId);

        await using (var beforeRejoin = await command.ExecuteReaderAsync())
        {
            Assert.That(await beforeRejoin.ReadAsync(), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(beforeRejoin.GetBoolean(0), Is.False);
                Assert.That(beforeRejoin.GetBoolean(1), Is.False);
                Assert.That(beforeRejoin.IsDBNull(2), Is.True);
            });
        }

        await projections.MemberJoinedAsync(rejoin, CancellationToken.None);
        await projections.MemberLeftAsync(left, CancellationToken.None);

        await using var reader = await command.ExecuteReaderAsync();
        Assert.That(await reader.ReadAsync(), Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(reader.GetBoolean(0), Is.True);
            Assert.That(reader.GetBoolean(1), Is.True);
            Assert.That(reader.GetFieldValue<DateTimeOffset>(2), Is.EqualTo(rejoinedAt));
            Assert.That(reader.GetInt64(3), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task OwnerJoinArrivesBeforeServerCreation_FillsNamesAndDoesNotDuplicateJournal()
    {
        await using var scope = worker.CreateAsyncScope();
        var projections = scope.ServiceProvider.GetRequiredService<UpdateReadModel>();
        var server = Guid.NewGuid();
        var owner = Guid.NewGuid();
        var channel = Guid.NewGuid();
        var joined = new MemberJoined(new Guid("00000000-0000-0000-0000-000000000002"), 1, Now, owner, server, null, Now)
        {
            UserDisplayName = "Owner"
        };
        var created = new ServerCreated(new Guid("00000000-0000-0000-0000-000000000001"), 1, Now, owner, server, "Server", Now)
        {
            DefaultChannelId = channel,
            ChannelName = "general"
        };

        await projections.MemberJoinedAsync(joined, CancellationToken.None);
        await projections.ServerCreatedAsync(created, CancellationToken.None);
        await projections.ServerCreatedAsync(created, CancellationToken.None);

        await using var command = CreateCommand("""
            SELECT user_server.server_name, member.is_owner, member.display_name, channel.channel_name,
                (SELECT count(*) FROM read_model.server_journal_entry WHERE event_id = @event AND payload->>'name' = 'Server')
            FROM read_model.user_server AS user_server
            JOIN read_model.server_member_view AS member USING (user_id, server_id)
            JOIN read_model.server_channel AS channel ON channel.server_id = user_server.server_id
            WHERE user_server.server_id = @server AND channel.channel_id = @channel;
            """);
        command.Parameters.AddWithValue("server", server);
        command.Parameters.AddWithValue("channel", channel);
        command.Parameters.AddWithValue("event", created.EventId);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.That(await reader.ReadAsync(), Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(reader.GetString(0), Is.EqualTo("Server"));
            Assert.That(reader.GetBoolean(1), Is.True);
            Assert.That(reader.GetString(2), Is.EqualTo("Owner"));
            Assert.That(reader.GetString(3), Is.EqualTo("general"));
            Assert.That(reader.GetInt64(4), Is.EqualTo(1));
        });
    }

    private NpgsqlCommand CreateCommand(string sql) => worker.GetRequiredService<NpgsqlDataSource>().CreateCommand(sql);
}
