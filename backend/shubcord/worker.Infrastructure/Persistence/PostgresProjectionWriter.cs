using System.Text.Json;
using Npgsql;
using worker.Application.Projections;
using worker.Application.State;

namespace worker.Infrastructure.Persistence;

internal sealed class PostgresProjectionWriter(NpgsqlConnection connection, NpgsqlTransaction transaction)
    : IProjectionWriter
{
    private static readonly string RecordChannelSql = SqlResources.Load("RecordChannel");
    private static readonly string LockMembershipSql = SqlResources.Load("LockMembership");
    private static readonly string ReadMembershipSql = SqlResources.Load("ReadMembership");
    private static readonly string RecordMembershipSql = SqlResources.Load("RecordMembership");
    private static readonly string JoinUserServerSql = SqlResources.Load("JoinUserServer");
    private static readonly string JoinServerMemberViewSql = SqlResources.Load("JoinServerMemberView");
    private static readonly string DeleteUserServerSql = SqlResources.Load("DeleteUserServer");
    private static readonly string DeleteServerMemberViewSql = SqlResources.Load("DeleteServerMemberView");
    private static readonly string FillMissingServerNamesSql = SqlResources.Load("FillMissingServerNames");
    private static readonly string RecordInviteSql = SqlResources.Load("RecordInvite");
    private static readonly string LockMessageSql = SqlResources.Load("LockMessage");
    private static readonly string ReadMessageSql = SqlResources.Load("ReadMessage");
    private static readonly string RecordMessageStateSql = SqlResources.Load("RecordMessageState");
    private static readonly string RecordChannelMessageSql = SqlResources.Load("RecordChannelMessage");
    private static readonly string ChangeCountersSql = SqlResources.Load("ChangeCounters");
    private static readonly string AppendJournalSql = SqlResources.Load("AppendJournal");

    private static readonly JsonSerializerOptions JournalJson = new(JsonSerializerDefaults.Web);

    public Task RecordChannelAsync(ChannelProjection channel, CancellationToken ct) =>
        ExecuteAsync(RecordChannelSql, ct,
            ("id", channel.Id), ("server", channel.ServerId), ("name", channel.Name), ("created", channel.CreatedAt));

    public async Task<MembershipState?> GetMembershipStateForUpdateAsync(
        Guid serverId, Guid userId, CancellationToken ct)
    {
        // Read the projection after any concurrent transaction for this membership has committed.
        await ExecuteAsync(LockMembershipSql, ct, ("server", serverId), ("user", userId));

        await using var command = BuildCommand(ReadMembershipSql, ("server", serverId), ("user", userId));
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct)
            ? new MembershipState(reader.GetGuid(0), reader.GetFieldValue<DateTimeOffset>(1), reader.GetBoolean(2))
            : null;
    }

    public Task RecordMembershipAsync(MembershipProjection membership, CancellationToken ct)
    {
        var parameters = new List<(string Name, object? Value)>
        {
            ("server", membership.ServerId),
            ("user", membership.UserId),
            ("occurred", membership.OccurredAt),
            ("event", membership.EventId),
            ("is_member", membership.IsMember)
        };
        var statements = new List<string> { RecordMembershipSql };

        if (membership.IsMember)
        {
            statements.Add(JoinUserServerSql);
            statements.Add(JoinServerMemberViewSql);
            parameters.Add(("server_name", membership.ServerName));
            parameters.Add(("display_name", membership.DisplayName));
            parameters.Add(("is_owner", membership.IsOwner));
        }
        else
        {
            statements.Add(DeleteUserServerSql);
            statements.Add(DeleteServerMemberViewSql);
        }

        return ExecuteBatchAsync(statements.ToArray(), ct, parameters.ToArray());
    }

    public Task FillMissingServerNamesAsync(Guid serverId, string name, CancellationToken ct) =>
        ExecuteAsync(FillMissingServerNamesSql, ct, ("server", serverId), ("name", name));

    public Task RecordInviteAsync(InviteProjection invite, CancellationToken ct) =>
        ExecuteAsync(RecordInviteSql, ct,
            ("id", invite.Id), ("server", invite.ServerId), ("creator", invite.CreatedBy),
            ("name", invite.CreatorDisplayName), ("created", invite.CreatedAt), ("expires", invite.ExpiresAt));

    public async Task<MessageState?> GetMessageStateForUpdateAsync(Guid messageId, CancellationToken ct)
    {
        // The transaction lock also serializes the first delivery, when there is no row to lock.
        await ExecuteAsync(LockMessageSql, ct, ("id", messageId));

        await using var command = BuildCommand(ReadMessageSql, ("id", messageId));
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? new MessageState(reader.GetInt32(0), reader.GetBoolean(1)) : null;
    }

    public Task RecordMessageAsync(MessageProjection message, CounterChange change, CancellationToken ct)
    {
        var parameters = new List<(string Name, object? Value)>
        {
            ("id", message.Id),
            ("server", message.ServerId),
            ("channel", message.ChannelId),
            ("author", message.AuthorId),
            ("name", message.AuthorDisplayName),
            ("body", message.Body),
            ("created", message.CreatedAt),
            ("edited", message.EditedAt),
            ("deleted", message.DeletedAt),
            ("revision", message.Revision)
        };
        var statements = new List<string> { RecordMessageStateSql, RecordChannelMessageSql };

        if (change.Total != 0 || change.Active != 0)
        {
            statements.Add(ChangeCountersSql);
            parameters.Add(("total", change.Total));
            parameters.Add(("active", change.Active));
        }

        return ExecuteBatchAsync(statements.ToArray(), ct, parameters.ToArray());
    }

    public Task AppendJournalAsync(JournalEntry entry, CancellationToken ct) =>
        ExecuteAsync(AppendJournalSql, ct,
            ("event", entry.EventId), ("server", entry.ServerId), ("occurred", entry.OccurredAt),
            ("type", ToDatabaseValue(entry.Type)),
            ("actor", entry.ActorId), ("actor_name", entry.ActorDisplayName), ("channel", entry.ChannelId),
            ("channel_name", entry.ChannelName),
            ("payload", JsonSerializer.Serialize(entry.Payload, entry.Payload.GetType(), JournalJson)));

    internal static string ToDatabaseValue(JournalEventType type) => type switch
    {
        JournalEventType.ServerCreated => "server_created",
        JournalEventType.ChannelCreated => "channel_created",
        JournalEventType.InviteCreated => "invite_created",
        JournalEventType.MemberJoined => "member_joined",
        JournalEventType.MemberLeft => "member_left",
        JournalEventType.MessageEdited => "message_edited",
        JournalEventType.MessageDeleted => "message_deleted",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
    };

    private async Task ExecuteAsync(string sql, CancellationToken ct, params (string Name, object? Value)[] parameters)
    {
        await using var command = BuildCommand(sql, parameters);
        await command.ExecuteNonQueryAsync(ct);
    }

    private async Task ExecuteBatchAsync(
        string[] statements, CancellationToken ct, params (string Name, object? Value)[] parameters)
    {
        await using var batch = BuildBatch(statements, parameters);
        await batch.ExecuteNonQueryAsync(ct);
    }

    private NpgsqlCommand BuildCommand(string sql, params (string Name, object? Value)[] parameters)
    {
        var command = new NpgsqlCommand(sql, connection, transaction);
        SqlParameters.AddTo(command.Parameters, sql, ToDictionary(parameters));
        return command;
    }

    private NpgsqlBatch BuildBatch(string[] statements, (string Name, object? Value)[] parameters)
    {
        var values = ToDictionary(parameters);
        var batch = new NpgsqlBatch(connection, transaction);
        foreach (var sql in statements)
        {
            var command = new NpgsqlBatchCommand(sql);
            SqlParameters.AddTo(command.Parameters, sql, values, rejectUnknown: false);
            batch.BatchCommands.Add(command);
        }

        SqlParameters.EnsureAllUsed(statements, values);
        return batch;
    }

    private static Dictionary<string, object?> ToDictionary((string Name, object? Value)[] parameters)
    {
        var values = new Dictionary<string, object?>(parameters.Length, StringComparer.Ordinal);
        foreach (var (name, value) in parameters)
        {
            if (!values.TryAdd(name, value))
                throw new InvalidOperationException($"SQL parameter '@{name}' is specified more than once.");
        }

        return values;
    }
}
