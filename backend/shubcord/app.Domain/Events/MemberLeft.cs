using app.Domain.Common;

namespace app.Domain.Events;

public sealed record MemberLeft : DomainEvent
{
    public MemberLeft(
        Guid serverId,
        Guid userId,
        DateTimeOffset leftAt)
        : base(userId, leftAt)
    {
        ServerId = serverId;
        LeftAt = leftAt;
    }

    public Guid ServerId { get; }

    public DateTimeOffset LeftAt { get; }
}
