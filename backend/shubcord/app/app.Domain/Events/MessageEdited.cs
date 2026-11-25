using app.Domain.Common;

namespace app.Domain.Events;

public sealed record MessageEdited : DomainEvent
{
    public MessageEdited(
        Guid messageId,
        Guid serverId,
        Guid channelId,
        Guid authorId,
        string body,
        DateTimeOffset createdAt,
        DateTimeOffset editedAt,
        int revision)
        : base(authorId, editedAt)
    {
        MessageId = messageId;
        ServerId = serverId;
        ChannelId = channelId;
        Body = body;
        CreatedAt = createdAt;
        EditedAt = editedAt;
        Revision = revision;
    }

    public Guid MessageId { get; }

    public Guid ServerId { get; }

    public Guid ChannelId { get; }

    public string Body { get; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset EditedAt { get; }

    public int Revision { get; }
}
