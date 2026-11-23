using app.Domain.Common;

namespace app.Domain.Events;

public sealed record MessageDeleted : DomainEvent
{
    public MessageDeleted(
        Guid messageId,
        Guid serverId,
        Guid channelId,
        Guid authorId,
        DateTimeOffset createdAt,
        DateTimeOffset? editedAt,
        DateTimeOffset deletedAt,
        int revision)
        : base(authorId, deletedAt)
    {
        MessageId = messageId;
        ServerId = serverId;
        ChannelId = channelId;
        CreatedAt = createdAt;
        EditedAt = editedAt;
        DeletedAt = deletedAt;
        Revision = revision;
    }

    public Guid MessageId { get; }

    public Guid ServerId { get; }

    public Guid ChannelId { get; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset? EditedAt { get; }

    public DateTimeOffset DeletedAt { get; }

    public int Revision { get; }
}
