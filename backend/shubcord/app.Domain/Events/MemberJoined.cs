using app.Domain.Common;

namespace app.Domain.Events;

public sealed record MemberJoined(
    Guid ServerId,
    Guid UserId,
    DateTimeOffset JoinedAt) : DomainEvent(UserId, JoinedAt);
