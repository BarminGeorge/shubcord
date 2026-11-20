using app.Domain.Common;

namespace app.Domain.Events;

public sealed record ServerCreated : DomainEvent
{
    public ServerCreated(
        Guid serverId,
        Guid ownerId,
        string name,
        DateTimeOffset createdAt)
        : base(ownerId, createdAt)
    {
        ServerId = serverId;
        Name = name;
        CreatedAt = createdAt;
    }

    public Guid ServerId { get; }

    public string Name { get; }

    public DateTimeOffset CreatedAt { get; }
}
