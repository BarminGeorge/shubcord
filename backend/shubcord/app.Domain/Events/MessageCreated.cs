using app.Domain.Common;

namespace app.Domain.Events;

public sealed record MessageCreated : DomainEvent
{
    public MessageCreated(
        Guid messageId,
        Guid serverId,
        Guid channelId,
        Guid authorId,
        string body,
        DateTimeOffset createdAt)
        : base(authorId, createdAt)
    {
        MessageId = messageId;
        ServerId = serverId;
        ChannelId = channelId;
        Body = body;
        CreatedAt = createdAt;
    }

    public Guid MessageId { get; }

    public Guid ServerId { get; }

    public Guid ChannelId { get; }

    public string Body { get; }

    public DateTimeOffset CreatedAt { get; }
}
