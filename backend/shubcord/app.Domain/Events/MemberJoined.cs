using app.Domain.Common;

namespace app.Domain.Events;

public sealed record MemberJoined : DomainEvent
{
    public MemberJoined(
        Guid serverId,
        Guid userId,
        string? inviteCode,
        DateTimeOffset joinedAt)
        : base(userId, joinedAt)
    {
        ServerId = serverId;
        InviteCode = inviteCode;
        JoinedAt = joinedAt;
    }

    public Guid ServerId { get; }

    public string? InviteCode { get; }

    public DateTimeOffset JoinedAt { get; }
}
