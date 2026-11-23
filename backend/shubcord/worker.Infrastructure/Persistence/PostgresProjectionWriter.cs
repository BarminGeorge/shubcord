using System.Text.Json;
using Npgsql;
using Npgsql.NameTranslation;
using NpgsqlTypes;
using worker.Application.Projections;
using worker.Domain.Memberships;
using worker.Domain.Messages;

namespace worker.Infrastructure.Persistence;

internal sealed class PostgresProjectionWriter(NpgsqlConnection connection, NpgsqlTransaction transaction)
    : IProjectionWriter
{
    private static readonly JsonSerializerOptions JournalJson = new(JsonSerializerDefaults.Web);

    public Task RecordChannelAsync(ChannelProjection channel, CancellationToken ct) =>
        ExecuteAsync("""
            INSERT INTO read_model.server_channel AS channel
                (channel_id, server_id, channel_name, created_at, total_count, active_count)
            VALUES (@id, @server, @name, @created, 0, 0)
            ON CONFLICT (channel_id) DO UPDATE
                SET channel_name = EXCLUDED.channel_name, created_at = EXCLUDED.created_at
                WHERE channel.channel_name IS NULL;
            """, ct,
            ("id", channel.Id), ("server", channel.ServerId), ("name", channel.Name), ("created", channel.CreatedAt));

    public async Task<MembershipState?> GetMembershipStateForUpdateAsync(
        Guid serverId, Guid userId, CancellationToken ct)
    {
        // Read the projection after any concurrent transaction for this membership has committed.
        await ExecuteAsync("""
            SELECT pg_advisory_xact_lock(hashtextextended(CAST(@server AS text) || CAST(@user AS text), 1));
            """, ct, ("server", serverId), ("user", userId));

        await using var command = CreateCommand("""
            SELECT event_id, occurred_at, is_member FROM read_model.membership_state
            WHERE server_id = @server AND user_id = @user;
            """, ("server", serverId), ("user", userId));
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct)
            ? new MembershipState(reader.GetGuid(0), reader.GetFieldValue<DateTimeOffset>(1), reader.GetBoolean(2))
            : null;
    }

    public async Task RecordMembershipAsync(MembershipProjection membership, CancellationToken ct)
    {
        await ExecuteAsync("""
            INSERT INTO read_model.membership_state (server_id, user_id, occurred_at, event_id, is_member)
            VALUES (@server, @user, @occurred, @event, @is_member)
            ON CONFLICT (server_id, user_id) DO UPDATE SET
                occurred_at = EXCLUDED.occurred_at, event_id = EXCLUDED.event_id, is_member = EXCLUDED.is_member;
            """, ct,
            ("server", membership.ServerId), ("user", membership.UserId), ("occurred", membership.OccurredAt),
            ("event", membership.EventId), ("is_member", membership.IsMember));

        if (membership.IsMember)
        {
            await ExecuteAsync("""
                INSERT INTO read_model.user_server AS existing (user_id, server_id, server_name, joined_at)
                VALUES (@user, @server, COALESCE(@server_name, (
                    SELECT server_name FROM read_model.user_server WHERE server_id = @server AND server_name IS NOT NULL LIMIT 1
                )), @occurred)
                ON CONFLICT (user_id, server_id) DO UPDATE SET
                    server_name = COALESCE(EXCLUDED.server_name, existing.server_name),
                    joined_at = EXCLUDED.joined_at;

                INSERT INTO read_model.server_member_view AS existing (server_id, user_id, display_name, is_owner, joined_at)
                VALUES (@server, @user, @display_name, @is_owner, @occurred)
                ON CONFLICT (server_id, user_id) DO UPDATE SET
                    display_name = COALESCE(EXCLUDED.display_name, existing.display_name),
                    is_owner = EXCLUDED.is_owner,
                    joined_at = EXCLUDED.joined_at;
                """, ct,
                ("server", membership.ServerId), ("user", membership.UserId), ("occurred", membership.OccurredAt),
                ("server_name", membership.ServerName), ("display_name", membership.DisplayName),
                ("is_owner", membership.IsOwner));
        }
        else
        {
            await ExecuteAsync("""
                DELETE FROM read_model.user_server WHERE user_id = @user AND server_id = @server;
                DELETE FROM read_model.server_member_view WHERE user_id = @user AND server_id = @server;
                """, ct, ("server", membership.ServerId), ("user", membership.UserId));
        }
    }

    public Task FillMissingServerNamesAsync(Guid serverId, string name, CancellationToken ct) =>
        ExecuteAsync("""
            UPDATE read_model.user_server SET server_name = @name
            WHERE server_id = @server AND server_name IS NULL;
            """, ct, ("server", serverId), ("name", name));

    public Task RecordInviteAsync(InviteProjection invite, CancellationToken ct) =>
        ExecuteAsync("""
            INSERT INTO read_model.server_invite (invite_id, server_id, created_by, creator_display_name, created_at, expires_at)
            VALUES (@id, @server, @creator, @name, @created, @expires)
            ON CONFLICT (invite_id) DO NOTHING;
            """, ct,
            ("id", invite.Id), ("server", invite.ServerId), ("creator", invite.CreatedBy),
            ("name", invite.CreatorDisplayName), ("created", invite.CreatedAt), ("expires", invite.ExpiresAt));

    public async Task<MessageState?> GetMessageStateForUpdateAsync(Guid messageId, CancellationToken ct)
    {
        // The transaction lock also serializes the first delivery, when there is no row to lock.
        await ExecuteAsync("""
            SELECT pg_advisory_xact_lock(hashtextextended(CAST(@id AS text), 0));
            """, ct, ("id", messageId));

        await using var command = CreateCommand("""
            SELECT revision, is_deleted FROM read_model.message_state WHERE message_id = @id;
            """, ("id", messageId));
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? new MessageState(reader.GetInt32(0), reader.GetBoolean(1)) : null;
    }

    public async Task RecordMessageAsync(MessageProjection message, CounterChange change, CancellationToken ct)
    {
        await ExecuteAsync("""
            INSERT INTO read_model.message_state (message_id, server_id, channel_id, revision, is_deleted, updated_at)
            VALUES (@id, @server, @channel, @revision, CAST(@deleted AS timestamptz) IS NOT NULL, now())
            ON CONFLICT (message_id) DO UPDATE SET
                revision = EXCLUDED.revision, is_deleted = EXCLUDED.is_deleted, updated_at = EXCLUDED.updated_at;

            INSERT INTO read_model.channel_message AS existing
                (message_id, server_id, channel_id, author_id, author_display_name, body, created_at, edited_at, deleted_at, revision)
            VALUES (@id, @server, @channel, @author, @name, @body, @created, @edited, @deleted, @revision)
            ON CONFLICT (message_id) DO UPDATE SET
                author_display_name = COALESCE(EXCLUDED.author_display_name, existing.author_display_name),
                body = EXCLUDED.body, edited_at = EXCLUDED.edited_at, deleted_at = EXCLUDED.deleted_at, revision = EXCLUDED.revision;
            """, ct,
            ("id", message.Id), ("server", message.ServerId), ("channel", message.ChannelId), ("author", message.AuthorId),
            ("name", message.AuthorDisplayName), ("body", message.Body), ("created", message.CreatedAt),
            ("edited", message.EditedAt), ("deleted", message.DeletedAt), ("revision", message.Revision));

        if (change.Total != 0 || change.Active != 0)
        {
            await ExecuteAsync("""
                INSERT INTO read_model.server_channel AS channel (channel_id, server_id, total_count, active_count)
                VALUES (@channel, @server, @total, @active)
                ON CONFLICT (channel_id) DO UPDATE SET
                    total_count = channel.total_count + EXCLUDED.total_count,
                    active_count = channel.active_count + EXCLUDED.active_count;
                """, ct, ("channel", message.ChannelId), ("server", message.ServerId),
                ("total", change.Total), ("active", change.Active));
        }
    }

    public Task AppendJournalAsync(JournalEntry entry, CancellationToken ct) =>
        ExecuteAsync("""
            INSERT INTO read_model.server_journal_entry
                (event_id, server_id, occurred_at, type, actor_id, actor_display_name, channel_id, channel_name, payload)
            VALUES (@event, @server, @occurred, CAST(@type AS read_model.server_event_type), @actor,
                COALESCE(@actor_name, (
                    SELECT display_name FROM read_model.server_member_view WHERE server_id = @server AND user_id = @actor
                )), @channel, COALESCE(@channel_name, (
                    SELECT channel_name FROM read_model.server_channel WHERE channel_id = @channel
                )), CAST(@payload AS jsonb))
            ON CONFLICT (event_id) DO NOTHING;
            """, ct,
            ("event", entry.EventId), ("server", entry.ServerId), ("occurred", entry.OccurredAt),
            ("type", NpgsqlSnakeCaseNameTranslator.ConvertToSnakeCase(entry.Type.ToString())),
            ("actor", entry.ActorId), ("actor_name", entry.ActorDisplayName), ("channel", entry.ChannelId),
            ("channel_name", entry.ChannelName),
            ("payload", JsonSerializer.Serialize(entry.Payload, entry.Payload.GetType(), JournalJson)));

    private async Task ExecuteAsync(string sql, CancellationToken ct, params (string Name, object? Value)[] parameters)
    {
        await using var command = CreateCommand(sql, parameters);
        await command.ExecuteNonQueryAsync(ct);
    }

    private NpgsqlCommand CreateCommand(string sql, params (string Name, object? Value)[] parameters)
    {
        var command = new NpgsqlCommand(sql, connection, transaction);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.Add(value is null
                ? new NpgsqlParameter(name, NpgsqlDbType.Unknown) { Value = DBNull.Value }
                : new NpgsqlParameter(name, value));
        }

        return command;
    }
}
