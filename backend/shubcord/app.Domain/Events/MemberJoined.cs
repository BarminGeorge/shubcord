using app.Domain.Common;

namespace app.Domain.Events;

public sealed record MemberJoined(
    Guid ServerId,
    Guid UserId,
    string? InviteCode,
    DateTimeOffset JoinedAt) : DomainEvent(UserId, JoinedAt);
