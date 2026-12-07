using app.Application.Contracts.Events;
using worker.Application.State;

namespace worker.Application.Projections;

public sealed class UpdateReadModel(IProjectionStore store)
{
    public Task ServerCreatedAsync(ServerCreated message, CancellationToken ct)
    {
        var owner = new MembershipProjection(
            message.ServerId, message.ActorId, message.Name, message.ActorDisplayName,
            true, true, message.CreatedAt, message.EventId);
        var journal = CreateJournalEntry(
            message, message.ServerId, JournalEventType.ServerCreated, new NameJournalPayload(message.Name));

        return store.InTransactionAsync(async writer =>
        {
            await ApplyMembershipAsync(writer, owner, ct);
            await writer.FillMissingServerNamesAsync(message.ServerId, message.Name, ct);

            if (message.DefaultChannelId is { } channelId && message.ChannelName is { } channelName)
                await writer.RecordChannelAsync(new ChannelProjection(channelId, message.ServerId, channelName, message.CreatedAt), ct);

            await writer.AppendJournalAsync(journal, ct);
        }, ct);
    }

    public Task ChannelCreatedAsync(ChannelCreated message, CancellationToken ct)
    {
        var channel = new ChannelProjection(message.ChannelId, message.ServerId, message.Name, message.CreatedAt);
        var journal = CreateJournalEntry(message, message.ServerId, JournalEventType.ChannelCreated,
            new NameJournalPayload(message.Name), message.ChannelId, message.Name);

        return store.InTransactionAsync(async writer =>
        {
            await writer.RecordChannelAsync(channel, ct);
            await writer.AppendJournalAsync(journal, ct);
        }, ct);
    }

    public Task InviteCreatedAsync(InviteCreated message, CancellationToken ct)
    {
        var invite = new InviteProjection(message.InviteId, message.ServerId, message.ActorId,
            message.ActorDisplayName, message.CreatedAt, message.ExpiresAt);
        var journal = CreateJournalEntry(message, message.ServerId, JournalEventType.InviteCreated,
            new InviteJournalPayload(message.Code, message.ExpiresAt));

        return store.InTransactionAsync(async writer =>
        {
            await writer.RecordInviteAsync(invite, ct);
            await writer.AppendJournalAsync(journal, ct);
        }, ct);
    }

    public Task MemberJoinedAsync(MemberJoined message, CancellationToken ct)
    {
        var membership = new MembershipProjection(message.ServerId, message.ActorId, message.ServerName,
            message.UserDisplayName ?? message.ActorDisplayName, message.InviteCode is null, true,
            message.JoinedAt, message.EventId);
        var journal = CreateJournalEntry(message, message.ServerId, JournalEventType.MemberJoined,
            new MemberJoinedJournalPayload(message.InviteCode), actorName: membership.DisplayName);
        return ProjectMembershipAsync(membership, journal, ct);
    }

    public Task MemberLeftAsync(MemberLeft message, CancellationToken ct)
    {
        var membership = new MembershipProjection(message.ServerId, message.ActorId, null,
            message.UserDisplayName ?? message.ActorDisplayName, false, false, message.OccurredAt, message.EventId);
        var journal = CreateJournalEntry(message, message.ServerId, JournalEventType.MemberLeft,
            new EmptyJournalPayload(), actorName: membership.DisplayName);
        return ProjectMembershipAsync(membership, journal, ct);
    }

    public Task MessageCreatedAsync(MessageCreated message, CancellationToken ct)
    {
        var projection = new MessageProjection(message.MessageId, message.ServerId, message.ChannelId, message.AuthorId,
            message.AuthorDisplayName ?? message.ActorDisplayName, message.Body, message.CreatedAt, message.EditedAt,
            message.DeletedAt, message.Revision);
        return ProjectMessageAsync(projection, null, ct);
    }

    public Task MessageEditedAsync(MessageEdited message, CancellationToken ct)
    {
        var projection = new MessageProjection(message.MessageId, message.ServerId, message.ChannelId, message.ActorId,
            message.AuthorDisplayName ?? message.ActorDisplayName, message.Body, message.CreatedAt, message.EditedAt,
            null, message.Revision);
        var journal = CreateJournalEntry(message, message.ServerId, JournalEventType.MessageEdited,
            new MessageRevisionJournalPayload(message.MessageId, message.Revision), message.ChannelId, message.ChannelName,
            projection.AuthorDisplayName);
        return ProjectMessageAsync(projection, journal, ct);
    }

    public Task MessageDeletedAsync(MessageDeleted message, CancellationToken ct)
    {
        var projection = new MessageProjection(message.MessageId, message.ServerId, message.ChannelId, message.ActorId,
            message.AuthorDisplayName ?? message.ActorDisplayName, null, message.CreatedAt, message.EditedAt,
            message.DeletedAt, message.Revision);
        var journal = CreateJournalEntry(message, message.ServerId, JournalEventType.MessageDeleted,
            new MessageRevisionJournalPayload(message.MessageId, message.Revision), message.ChannelId, message.ChannelName,
            projection.AuthorDisplayName);
        return ProjectMessageAsync(projection, journal, ct);
    }

    private Task ProjectMembershipAsync(MembershipProjection membership, JournalEntry journal, CancellationToken ct) =>
        store.InTransactionAsync(async writer =>
        {
            await writer.AppendJournalAsync(journal, ct);
            await ApplyMembershipAsync(writer, membership, ct);
        }, ct);

    private static async Task ApplyMembershipAsync(IProjectionWriter writer, MembershipProjection membership, CancellationToken ct)
    {
        var previous = await writer.GetMembershipStateForUpdateAsync(membership.ServerId, membership.UserId, ct);
        if (membership.State.ShouldApplyAfter(previous))
            await writer.RecordMembershipAsync(membership, ct);
    }

    private Task ProjectMessageAsync(MessageProjection message, JournalEntry? journal, CancellationToken ct) =>
        store.InTransactionAsync(async writer =>
        {
            var previous = await writer.GetMessageStateForUpdateAsync(message.Id, ct);
            var change = MessageState.GetCounterChange(previous, message.State);
            if (change is { } counterChange)
                await writer.RecordMessageAsync(message, counterChange, ct);

            if (journal is not null)
                await writer.AppendJournalAsync(journal, ct);
        }, ct);

    private static JournalEntry CreateJournalEntry(
        IntegrationEvent message, Guid serverId, JournalEventType type, JournalPayload payload,
        Guid? channelId = null, string? channelName = null, string? actorName = null) =>
        new(message.EventId, serverId, message.OccurredAt, type, message.ActorId, actorName ?? message.ActorDisplayName,
            channelId, channelName, payload);
}
