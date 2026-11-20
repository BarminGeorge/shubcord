using app.Domain.Common;

namespace app.Domain.Events;

public sealed record ChannelCreated : DomainEvent
{
    public ChannelCreated(
        Guid channelId,
        Guid serverId,
        string name,
        Guid createdBy,
        DateTimeOffset createdAt)
        : base(createdBy, createdAt)
    {
        ChannelId = channelId;
        ServerId = serverId;
        Name = name;
        CreatedAt = createdAt;
    }

    public Guid ChannelId { get; }

    public Guid ServerId { get; }

    public string Name { get; }

    public DateTimeOffset CreatedAt { get; }
}
