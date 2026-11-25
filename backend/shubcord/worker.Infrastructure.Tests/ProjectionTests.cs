using app.Application.Contracts.Events;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NUnit.Framework;
using worker.Application.Projections;

namespace worker.Infrastructure.Tests;

[TestFixture]
public class ProjectionTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 23, 12, 0, 0, TimeSpan.Zero);
    private TestWorker worker = null!;

    [OneTimeSetUp]
    public async Task StartWorkerAsync() =>
        worker = await TestWorker.CreateAsync(PostgresFixture.Postgres.GetConnectionString());

    [OneTimeTearDown]
    public async Task StopWorkerAsync() => await worker.DisposeAsync();

    [Test]
    public async Task DeleteArrivesFirstAndIsRedelivered_CountsTombstoneOnce()
    {
        await using var firstScope = worker.Services.CreateAsyncScope();
        await using var secondScope = worker.Services.CreateAsyncScope();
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
        await using var scope = worker.Services.CreateAsyncScope();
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
        await using var scope = worker.Services.CreateAsyncScope();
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

    [Test]
    public async Task ServerCreated_ProjectsOwnerMembershipChannelAndJournal()
    {
        await using var scope = worker.Services.CreateAsyncScope();
        var projections = scope.ServiceProvider.GetRequiredService<UpdateReadModel>();
        var server = Guid.NewGuid();
        var owner = Guid.NewGuid();
        var channel = Guid.NewGuid();
        var created = new ServerCreated(Guid.NewGuid(), 1, Now, owner, server, "Server", Now)
        {
            DefaultChannelId = channel,
            ChannelName = "general",
            ActorDisplayName = "Owner"
        };

        await projections.ServerCreatedAsync(created, CancellationToken.None);

        await using var command = CreateCommand("""
            SELECT user_server.server_name, user_server.joined_at, member.display_name, member.is_owner,
                channel.channel_name, channel.total_count, channel.active_count,
                journal.type::text, journal.actor_display_name, journal.payload->>'name'
            FROM read_model.user_server AS user_server
            JOIN read_model.server_member_view AS member USING (user_id, server_id)
            JOIN read_model.server_channel AS channel ON channel.server_id = user_server.server_id
            JOIN read_model.server_journal_entry AS journal ON journal.server_id = user_server.server_id
            WHERE user_server.server_id = @server AND user_server.user_id = @owner AND channel.channel_id = @channel;
            """);
        command.Parameters.AddWithValue("server", server);
        command.Parameters.AddWithValue("owner", owner);
        command.Parameters.AddWithValue("channel", channel);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.That(await reader.ReadAsync(), Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(reader.GetString(0), Is.EqualTo("Server"));
            Assert.That(reader.GetFieldValue<DateTimeOffset>(1), Is.EqualTo(Now));
            Assert.That(reader.GetString(2), Is.EqualTo("Owner"));
            Assert.That(reader.GetBoolean(3), Is.True);
            Assert.That(reader.GetString(4), Is.EqualTo("general"));
            Assert.That(reader.GetInt64(5), Is.Zero);
            Assert.That(reader.GetInt64(6), Is.Zero);
            Assert.That(reader.GetString(7), Is.EqualTo("server_created"));
            Assert.That(reader.GetString(8), Is.EqualTo("Owner"));
            Assert.That(reader.GetString(9), Is.EqualTo("Server"));
        });
    }

    [Test]
    public async Task ChannelCreated_FillsChannelCreatedByMessageAndKeepsCounters()
    {
        await using var scope = worker.Services.CreateAsyncScope();
        var projections = scope.ServiceProvider.GetRequiredService<UpdateReadModel>();
        var channel = Guid.NewGuid();
        var server = Guid.NewGuid();
        var created = new MessageCreated(
            Guid.NewGuid(), 1, Now, Guid.NewGuid(), Guid.NewGuid(), server, channel, Guid.NewGuid(),
            "Hello", Now, null, null, 1);

        await projections.MessageCreatedAsync(created, CancellationToken.None);
        var createdAt = Now.AddSeconds(1);
        await projections.ChannelCreatedAsync(
            new ChannelCreated(Guid.NewGuid(), 1, createdAt, Guid.NewGuid(), channel, server, "general", createdAt),
            CancellationToken.None);

        await using var command = CreateCommand("""
            SELECT channel_name, created_at, total_count, active_count
            FROM read_model.server_channel WHERE channel_id = @channel;
            """);
        command.Parameters.AddWithValue("channel", channel);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.That(await reader.ReadAsync(), Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(reader.GetString(0), Is.EqualTo("general"));
            Assert.That(reader.GetFieldValue<DateTimeOffset>(1), Is.EqualTo(createdAt));
            Assert.That(reader.GetInt64(2), Is.EqualTo(1));
            Assert.That(reader.GetInt64(3), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task InviteCreated_IsIdempotent()
    {
        await using var scope = worker.Services.CreateAsyncScope();
        var projections = scope.ServiceProvider.GetRequiredService<UpdateReadModel>();
        var invite = new InviteCreated(
            Guid.NewGuid(), 1, Now, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "code", Now, Now.AddDays(1));

        await projections.InviteCreatedAsync(invite, CancellationToken.None);
        await projections.InviteCreatedAsync(invite, CancellationToken.None);

        await using var command = CreateCommand("""
            SELECT count(*), (SELECT count(*) FROM read_model.server_journal_entry WHERE event_id = @event)
            FROM read_model.server_invite WHERE invite_id = @invite;
            """);
        command.Parameters.AddWithValue("invite", invite.InviteId);
        command.Parameters.AddWithValue("event", invite.EventId);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.That(await reader.ReadAsync(), Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(reader.GetInt64(0), Is.EqualTo(1));
            Assert.That(reader.GetInt64(1), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task MessageCreated_DuplicateDoesNotDoubleCount()
    {
        await using var scope = worker.Services.CreateAsyncScope();
        var projections = scope.ServiceProvider.GetRequiredService<UpdateReadModel>();
        var created = new MessageCreated(
            Guid.NewGuid(), 1, Now, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "Hello", Now, null, null, 1);

        await projections.MessageCreatedAsync(created, CancellationToken.None);
        await projections.MessageCreatedAsync(created, CancellationToken.None);

        await using var command = CreateCommand("""
            SELECT total_count, active_count FROM read_model.server_channel WHERE channel_id = @channel;
            """);
        command.Parameters.AddWithValue("channel", created.ChannelId);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.That(await reader.ReadAsync(), Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(reader.GetInt64(0), Is.EqualTo(1));
            Assert.That(reader.GetInt64(1), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task MessageEdited_UpdatesBodyAndJournal()
    {
        await using var scope = worker.Services.CreateAsyncScope();
        var projections = scope.ServiceProvider.GetRequiredService<UpdateReadModel>();
        var author = Guid.NewGuid();
        var created = new MessageCreated(
            Guid.NewGuid(), 1, Now, author, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), author,
            "Hello", Now, null, null, 1);
        await projections.MessageCreatedAsync(created, CancellationToken.None);

        var editedAt = Now.AddMinutes(1);
        var edited = new MessageEdited(
            Guid.NewGuid(), 1, editedAt, author, created.MessageId, created.ServerId, created.ChannelId,
            "Edited", Now, editedAt, 2);
        await projections.MessageEditedAsync(edited, CancellationToken.None);

        await using var command = CreateCommand("""
            SELECT message.body, message.revision, message.edited_at,
                journal.payload->>'revision'
            FROM read_model.channel_message AS message
            JOIN read_model.server_journal_entry AS journal ON journal.event_id = @event
            WHERE message.message_id = @message;
            """);
        command.Parameters.AddWithValue("message", created.MessageId);
        command.Parameters.AddWithValue("event", edited.EventId);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.That(await reader.ReadAsync(), Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(reader.GetString(0), Is.EqualTo("Edited"));
            Assert.That(reader.GetInt32(1), Is.EqualTo(2));
            Assert.That(reader.GetFieldValue<DateTimeOffset>(2), Is.EqualTo(editedAt));
            Assert.That(reader.GetString(3), Is.EqualTo("2"));
        });
    }

    [Test]
    public async Task MessageDeleted_DecrementsActiveCount()
    {
        await using var scope = worker.Services.CreateAsyncScope();
        var projections = scope.ServiceProvider.GetRequiredService<UpdateReadModel>();
        var author = Guid.NewGuid();
        var created = new MessageCreated(
            Guid.NewGuid(), 1, Now, author, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), author,
            "Hello", Now, null, null, 1);
        await projections.MessageCreatedAsync(created, CancellationToken.None);

        var deletedAt = Now.AddMinutes(1);
        var deleted = new MessageDeleted(
            Guid.NewGuid(), 1, deletedAt, author, created.MessageId, created.ServerId, created.ChannelId,
            Now, null, deletedAt, 2);
        await projections.MessageDeletedAsync(deleted, CancellationToken.None);

        await using var command = CreateCommand("""
            SELECT message.body IS NULL, channel.total_count, channel.active_count
            FROM read_model.channel_message AS message
            JOIN read_model.server_channel AS channel ON channel.channel_id = message.channel_id
            WHERE message.message_id = @message;
            """);
        command.Parameters.AddWithValue("message", created.MessageId);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.That(await reader.ReadAsync(), Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(reader.GetBoolean(0), Is.True);
            Assert.That(reader.GetInt64(1), Is.EqualTo(1));
            Assert.That(reader.GetInt64(2), Is.Zero);
        });
    }

    [Test]
    public async Task MemberLeft_UsesStoredDisplayNameWhenEventOmitsIt()
    {
        await using var scope = worker.Services.CreateAsyncScope();
        var projections = scope.ServiceProvider.GetRequiredService<UpdateReadModel>();
        var server = Guid.NewGuid();
        var user = Guid.NewGuid();
        var joined = new MemberJoined(Guid.NewGuid(), 1, Now, user, server, "invite", Now)
        {
            ServerName = "Server",
            UserDisplayName = "Member"
        };
        await projections.MemberJoinedAsync(joined, CancellationToken.None);

        var left = new MemberLeft(Guid.NewGuid(), 1, Now.AddMinutes(1), user, server);
        await projections.MemberLeftAsync(left, CancellationToken.None);

        await using var command = CreateCommand("""
            SELECT journal.actor_display_name,
                EXISTS (SELECT 1 FROM read_model.user_server WHERE user_id = @user AND server_id = @server),
                EXISTS (SELECT 1 FROM read_model.server_member_view WHERE user_id = @user AND server_id = @server)
            FROM read_model.server_journal_entry AS journal WHERE journal.event_id = @event;
            """);
        command.Parameters.AddWithValue("event", left.EventId);
        command.Parameters.AddWithValue("user", user);
        command.Parameters.AddWithValue("server", server);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.That(await reader.ReadAsync(), Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(reader.GetString(0), Is.EqualTo("Member"));
            Assert.That(reader.GetBoolean(1), Is.False);
            Assert.That(reader.GetBoolean(2), Is.False);
        });
    }

    [Test]
    public async Task MemberJoined_DoesNotClearOwnerFlag()
    {
        await using var scope = worker.Services.CreateAsyncScope();
        var projections = scope.ServiceProvider.GetRequiredService<UpdateReadModel>();
        var server = Guid.NewGuid();
        var owner = Guid.NewGuid();
        await projections.ServerCreatedAsync(
            new ServerCreated(Guid.NewGuid(), 1, Now, owner, server, "Server", Now) { ActorDisplayName = "Owner" },
            CancellationToken.None);

        await projections.MemberJoinedAsync(
            new MemberJoined(Guid.NewGuid(), 1, Now.AddMinutes(1), owner, server, "invite", Now.AddMinutes(1))
            {
                ServerName = "Server",
                UserDisplayName = "Owner"
            },
            CancellationToken.None);

        await using var command = CreateCommand("""
            SELECT is_owner FROM read_model.server_member_view WHERE server_id = @server AND user_id = @owner;
            """);
        command.Parameters.AddWithValue("server", server);
        command.Parameters.AddWithValue("owner", owner);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.That(await reader.ReadAsync(), Is.True);
        Assert.That(reader.GetBoolean(0), Is.True);
    }

    [Test]
    public async Task ServerCreated_FillsMissingServerNamesForEarlierJoins()
    {
        await using var scope = worker.Services.CreateAsyncScope();
        var projections = scope.ServiceProvider.GetRequiredService<UpdateReadModel>();
        var server = Guid.NewGuid();
        var user = Guid.NewGuid();
        await projections.MemberJoinedAsync(
            new MemberJoined(Guid.NewGuid(), 1, Now, user, server, null, Now) { UserDisplayName = "Member" },
            CancellationToken.None);

        await projections.ServerCreatedAsync(
            new ServerCreated(Guid.NewGuid(), 1, Now.AddMinutes(1), Guid.NewGuid(), server, "Server", Now.AddMinutes(1)),
            CancellationToken.None);

        await using var command = CreateCommand("""
            SELECT server_name FROM read_model.user_server WHERE server_id = @server AND user_id = @user;
            """);
        command.Parameters.AddWithValue("server", server);
        command.Parameters.AddWithValue("user", user);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.That(await reader.ReadAsync(), Is.True);
        Assert.That(reader.GetString(0), Is.EqualTo("Server"));
    }

    private NpgsqlCommand CreateCommand(string sql) =>
        worker.Services.GetRequiredService<NpgsqlDataSource>().CreateCommand(sql);
}
