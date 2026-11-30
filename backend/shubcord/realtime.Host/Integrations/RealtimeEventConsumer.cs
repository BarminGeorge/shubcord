using app.Application.Contracts.Events;
using MassTransit;
using realtime.Host.Application;
using realtime.Host.State;
using realtime.Host.Transport;

namespace realtime.Host.Integrations;

internal sealed class RealtimeEventConsumer(MembershipChecks checks, ServerSubscriptions subscriptions, RealtimeSender sender)
    : IConsumer<ChannelCreated>, IConsumer<MemberJoined>, IConsumer<MemberLeft>, IConsumer<MessageCreated>,
        IConsumer<MessageEdited>, IConsumer<MessageDeleted>
{
    public Task Consume(ConsumeContext<ChannelCreated> context)
    {
        var message = context.Message;
        return Deliver(context, message.ServerId,
            message.ChannelId != Guid.Empty && message.CreatedAt != default && !string.IsNullOrWhiteSpace(message.Name),
            new
            {
                message.EventId,
                message.EventVersion,
                message.OccurredAt,
                message.ActorId,
                message.ActorDisplayName,
                message.ChannelId,
                message.ServerId,
                message.Name,
                createdBy = message.ActorId,
                message.CreatedAt
            });
    }

    public Task Consume(ConsumeContext<MemberJoined> context)
    {
        var message = context.Message;
        Validate(message, message.ServerId, message.JoinedAt != default);
        return checks.MembershipChangedAsync(message.ActorId, message.ServerId, nameof(MemberJoined),
            new
            {
                message.EventId,
                message.EventVersion,
                message.OccurredAt,
                message.ActorId,
                message.ActorDisplayName,
                message.ServerId,
                userId = message.ActorId,
                message.InviteCode,
                message.JoinedAt
            }, context.CancellationToken);
    }

    public Task Consume(ConsumeContext<MemberLeft> context)
    {
        var message = context.Message;
        Validate(message, message.ServerId, true);
        return checks.MembershipChangedAsync(message.ActorId, message.ServerId, nameof(MemberLeft),
            new
            {
                message.EventId,
                message.EventVersion,
                message.OccurredAt,
                message.ActorId,
                message.ActorDisplayName,
                message.ServerId,
                userId = message.ActorId
            }, context.CancellationToken);
    }

    public Task Consume(ConsumeContext<MessageCreated> context)
    {
        var message = context.Message;
        return Deliver(context, message.ServerId,
            ValidMessage(message.MessageId, message.ChannelId, message.AuthorId, message.CreatedAt, message.Revision) &&
            !string.IsNullOrWhiteSpace(message.Body));
    }

    public Task Consume(ConsumeContext<MessageEdited> context)
    {
        var message = context.Message;
        return Deliver(context, message.ServerId,
            ValidMessage(message.MessageId, message.ChannelId, message.ActorId, message.CreatedAt, message.Revision) &&
            !string.IsNullOrWhiteSpace(message.Body) && message.EditedAt != default,
            new MessageNotification(message, message.ServerId, message.ChannelId, message.MessageId, message.Body,
                message.CreatedAt, message.EditedAt, null, message.Revision, message.AuthorDisplayName, message.ChannelName));
    }

    public Task Consume(ConsumeContext<MessageDeleted> context)
    {
        var message = context.Message;
        return Deliver(context, message.ServerId,
            ValidMessage(message.MessageId, message.ChannelId, message.ActorId, message.CreatedAt, message.Revision) &&
            message.DeletedAt != default,
            new MessageNotification(message, message.ServerId, message.ChannelId, message.MessageId, null,
                message.CreatedAt, message.EditedAt, message.DeletedAt, message.Revision, message.AuthorDisplayName, message.ChannelName));
    }

    private Task Deliver<T>(ConsumeContext<T> context, Guid serverId, bool valid, object? payload = null) where T : IntegrationEvent
    {
        Validate(context.Message, serverId, valid);
        return sender.SendAsync(new Notification(typeof(T).Name, payload ?? context.Message,
            subscriptions.GetRecipients(serverId)), context.CancellationToken);
    }

    private static bool ValidMessage(Guid messageId, Guid channelId, Guid authorId, DateTimeOffset createdAt, int revision) =>
        messageId != Guid.Empty && channelId != Guid.Empty && authorId != Guid.Empty && createdAt != default && revision > 0;

    private static void Validate(IntegrationEvent message, Guid serverId, bool valid)
    {
        if (!valid || message.EventVersion != 1 || message.EventId == Guid.Empty || serverId == Guid.Empty ||
            message.ActorId == Guid.Empty || message.OccurredAt == default)
            throw new InvalidDataException("Invalid realtime event.");
    }

    private sealed class MessageNotification(IntegrationEvent message, Guid serverId, Guid channelId,
        Guid messageId, string? body, DateTimeOffset createdAt, DateTimeOffset? editedAt, DateTimeOffset? deletedAt,
        int revision, string? authorDisplayName, string? channelName)
    {
        public Guid EventId => message.EventId;
        public int EventVersion => message.EventVersion;
        public DateTimeOffset OccurredAt => message.OccurredAt;
        public Guid ActorId => message.ActorId;
        public string? ActorDisplayName => message.ActorDisplayName;
        public Guid ServerId { get; } = serverId;
        public Guid ChannelId { get; } = channelId;
        public Guid MessageId { get; } = messageId;
        public Guid AuthorId => message.ActorId;
        public string? Body { get; } = body;
        public DateTimeOffset CreatedAt { get; } = createdAt;
        public DateTimeOffset? EditedAt { get; } = editedAt;
        public DateTimeOffset? DeletedAt { get; } = deletedAt;
        public int Revision { get; } = revision;
        public string? AuthorDisplayName { get; } = authorDisplayName;
        public string? ChannelName { get; } = channelName;
    }
}
