using app.Domain.Common;

namespace app.Domain.Events;

public sealed record InviteCreated(
    Guid InviteId,
    Guid ServerId,
    Guid CreatedBy,
    string Code,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt) : DomainEvent(CreatedBy, CreatedAt);
