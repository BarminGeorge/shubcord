using app.Domain.Common;

namespace app.Domain.Events;

public sealed record InviteCreated : DomainEvent
{
    public InviteCreated(
        Guid inviteId,
        Guid serverId,
        Guid createdBy,
        string code,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt)
        : base(createdBy, createdAt)
    {
        InviteId = inviteId;
        ServerId = serverId;
        Code = code;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
    }

    public Guid InviteId { get; }

    public Guid ServerId { get; }

    public string Code { get; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset ExpiresAt { get; }
}
