using app.Application.Contracts.Events;
using MassTransit;
using Microsoft.Extensions.Logging;
using realtime.Host.Application;
using realtime.Host.State;
using realtime.Host.Transport;

namespace realtime.Host.Integrations;

internal sealed class RealtimeEventConsumer(
    MembershipChecks checks,
    ServerSubscriptions subscriptions,
    RealtimeSender sender,
    ILogger<RealtimeEventConsumer> logger)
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
        logger.LogInformation(
            "Applying realtime membership change {EventType} {EventId} for user {UserId} on server {ServerId}.",
            nameof(MemberJoined), message.EventId, message.ActorId, message.ServerId);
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
        logger.LogInformation(
            "Applying realtime membership change {EventType} {EventId} for user {UserId} on server {ServerId}.",
            nameof(MemberLeft), message.EventId, message.ActorId, message.ServerId);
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
            !string.IsNullOrWhiteSpace(message.Body), messageCreatedAt: message.CreatedAt);
    }

    public Task Consume(ConsumeContext<MessageEdited> context)
    {
        var message = context.Message;
        return Deliver(context, message.ServerId,
            ValidMessage(message.MessageId, message.ChannelId, message.ActorId, message.CreatedAt, message.Revision) &&
            !string.IsNullOrWhiteSpace(message.Body) && message.EditedAt != default,
            new
            {
                message.EventId,
                message.EventVersion,
                message.OccurredAt,
                message.ActorId,
                message.ActorDisplayName,
                message.ServerId,
                message.ChannelId,
                message.MessageId,
                authorId = message.ActorId,
                message.Body,
                message.CreatedAt,
                message.EditedAt,
                deletedAt = (DateTimeOffset?)null,
                message.Revision,
                message.AuthorDisplayName,
                message.ChannelName
            });
    }

    public Task Consume(ConsumeContext<MessageDeleted> context)
    {
        var message = context.Message;
        return Deliver(context, message.ServerId,
            ValidMessage(message.MessageId, message.ChannelId, message.ActorId, message.CreatedAt, message.Revision) &&
            message.DeletedAt != default,
            new
            {
                message.EventId,
                message.EventVersion,
                message.OccurredAt,
                message.ActorId,
                message.ActorDisplayName,
                message.ServerId,
                message.ChannelId,
                message.MessageId,
                authorId = message.ActorId,
                body = (string?)null,
                message.CreatedAt,
                message.EditedAt,
                message.DeletedAt,
                message.Revision,
                message.AuthorDisplayName,
                message.ChannelName
            });
    }

    private Task Deliver<T>(ConsumeContext<T> context, Guid serverId, bool valid, object? payload = null,
        DateTimeOffset? messageCreatedAt = null) where T : IntegrationEvent
    {
        Validate(context.Message, serverId, valid);
        var recipients = subscriptions.GetRecipients(serverId);
        logger.LogInformation(
            "Delivering realtime {EventType} {EventId} to {RecipientCount} connections.",
            typeof(T).Name, context.Message.EventId, recipients.Length);
        return sender.SendAsync(new Notification(typeof(T).Name, payload ?? context.Message, recipients),
            context.CancellationToken, messageCreatedAt);
    }

    private static bool ValidMessage(Guid messageId, Guid channelId, Guid authorId, DateTimeOffset createdAt, int revision) =>
        messageId != Guid.Empty && channelId != Guid.Empty && authorId != Guid.Empty && createdAt != default && revision > 0;

    private static void Validate(IntegrationEvent message, Guid serverId, bool valid)
    {
        if (!valid || message.EventVersion != 1 || message.EventId == Guid.Empty || serverId == Guid.Empty ||
            message.ActorId == Guid.Empty || message.OccurredAt == default)
            throw new InvalidDataException("Invalid realtime event.");
    }
}
