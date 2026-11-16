using app.Domain.Common;

namespace app.Domain.Events;

public sealed record MemberLeft(
    Guid ServerId,
    Guid UserId,
    DateTimeOffset LeftAt) : DomainEvent(UserId, LeftAt);
