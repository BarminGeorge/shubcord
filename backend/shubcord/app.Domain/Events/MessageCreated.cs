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
        DateTimeOffset createdAt,
        DateTimeOffset? editedAt,
        DateTimeOffset? deletedAt,
        int revision)
        : base(authorId, createdAt)
    {
        MessageId = messageId;
        ServerId = serverId;
        ChannelId = channelId;
        AuthorId = authorId;
        Body = body;
        CreatedAt = createdAt;
        EditedAt = editedAt;
        DeletedAt = deletedAt;
        Revision = revision;
    }

    public Guid MessageId { get; }

    public Guid ServerId { get; }

    public Guid ChannelId { get; }

    public Guid AuthorId { get; }

    public string Body { get; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset? EditedAt { get; }

    public DateTimeOffset? DeletedAt { get; }

    public int Revision { get; }
}
