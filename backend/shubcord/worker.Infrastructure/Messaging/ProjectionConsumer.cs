using app.Application.Contracts.Events;
using MassTransit;
using worker.Application.Projections;

namespace worker.Infrastructure.Messaging;

internal sealed class ProjectionConsumer(UpdateReadModel projections) :
    IConsumer<ServerCreated>,
    IConsumer<ChannelCreated>,
    IConsumer<InviteCreated>,
    IConsumer<MemberJoined>,
    IConsumer<MemberLeft>,
    IConsumer<MessageCreated>,
    IConsumer<MessageEdited>,
    IConsumer<MessageDeleted>
{
    public Task Consume(ConsumeContext<ServerCreated> context)
    {
        var message = Validate(context.Message);
        var owner = new MembershipProjection(
            message.ServerId, message.ActorId, message.Name, message.ActorDisplayName,
            true, true, message.CreatedAt, message.EventId);
        var channel = message.DefaultChannelId is { } channelId && message.ChannelName is { } channelName
            ? new ChannelProjection(channelId, message.ServerId, channelName, message.CreatedAt)
            : null;
        var journal = Journal(message, message.ServerId, JournalEventType.ServerCreated, new { name = message.Name });
        return projections.ServerCreatedAsync(owner, channel, journal, context.CancellationToken);
    }

    public Task Consume(ConsumeContext<ChannelCreated> context)
    {
        var message = Validate(context.Message);
        var channel = new ChannelProjection(message.ChannelId, message.ServerId, message.Name, message.CreatedAt);
        var journal = Journal(message, message.ServerId, JournalEventType.ChannelCreated,
            new { name = message.Name }, message.ChannelId, message.Name);
        return projections.ChannelCreatedAsync(channel, journal, context.CancellationToken);
    }

    public Task Consume(ConsumeContext<InviteCreated> context)
    {
        var message = Validate(context.Message);
        var invite = new InviteProjection(message.InviteId, message.ServerId, message.ActorId,
            message.ActorDisplayName, message.CreatedAt, message.ExpiresAt);
        var journal = Journal(message, message.ServerId, JournalEventType.InviteCreated,
            new { code = message.Code, expiresAt = message.ExpiresAt });
        return projections.InviteCreatedAsync(invite, journal, context.CancellationToken);
    }

    public Task Consume(ConsumeContext<MemberJoined> context)
    {
        var message = Validate(context.Message);
        var membership = new MembershipProjection(message.ServerId, message.ActorId, message.ServerName,
            message.UserDisplayName ?? message.ActorDisplayName, message.InviteCode is null, true,
            message.JoinedAt, message.EventId);
        var journal = Journal(message, message.ServerId, JournalEventType.MemberJoined,
            new { inviteCode = message.InviteCode });
        return projections.MembershipChangedAsync(membership, journal, context.CancellationToken);
    }

    public Task Consume(ConsumeContext<MemberLeft> context)
    {
        var message = Validate(context.Message);
        var membership = new MembershipProjection(message.ServerId, message.ActorId, null,
            message.UserDisplayName ?? message.ActorDisplayName, false, false, message.OccurredAt, message.EventId);
        var journal = Journal(message, message.ServerId, JournalEventType.MemberLeft, new { });
        return projections.MembershipChangedAsync(membership, journal, context.CancellationToken);
    }

    public Task Consume(ConsumeContext<MessageCreated> context)
    {
        var message = Validate(context.Message);
        var projection = new MessageProjection(message.MessageId, message.ServerId, message.ChannelId, message.AuthorId,
            message.AuthorDisplayName ?? message.ActorDisplayName, message.Body, message.CreatedAt, message.EditedAt,
            message.DeletedAt, message.Revision);
        return projections.MessageChangedAsync(projection, null, context.CancellationToken);
    }

    public Task Consume(ConsumeContext<MessageEdited> context)
    {
        var message = Validate(context.Message);
        var projection = new MessageProjection(message.MessageId, message.ServerId, message.ChannelId, message.ActorId,
            message.AuthorDisplayName ?? message.ActorDisplayName, message.Body, message.CreatedAt, message.EditedAt,
            null, message.Revision);
        var journal = Journal(message, message.ServerId, JournalEventType.MessageEdited,
            new { messageId = message.MessageId, revision = message.Revision }, message.ChannelId, message.ChannelName);
        return projections.MessageChangedAsync(projection, journal, context.CancellationToken);
    }

    public Task Consume(ConsumeContext<MessageDeleted> context)
    {
        var message = Validate(context.Message);
        var projection = new MessageProjection(message.MessageId, message.ServerId, message.ChannelId, message.ActorId,
            message.AuthorDisplayName ?? message.ActorDisplayName, null, message.CreatedAt, message.EditedAt,
            message.DeletedAt, message.Revision);
        var journal = Journal(message, message.ServerId, JournalEventType.MessageDeleted,
            new { messageId = message.MessageId, revision = message.Revision }, message.ChannelId, message.ChannelName);
        return projections.MessageChangedAsync(projection, journal, context.CancellationToken);
    }

    private static T Validate<T>(T message) where T : IntegrationEvent
    {
        if (message.EventVersion != 1 || message.EventId == Guid.Empty)
            throw new NotSupportedException($"Invalid envelope for {typeof(T).Name}, event {message.EventId}.");

        return message;
    }

    private static JournalEntry Journal(IntegrationEvent message, Guid serverId, JournalEventType type,
        object payload, Guid? channelId = null, string? channelName = null) =>
        new(message.EventId, serverId, message.OccurredAt, type, message.ActorId, message.ActorDisplayName,
            channelId, channelName, payload);
}
