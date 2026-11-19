using app.Domain.Common;

namespace app.Domain.Events;

public sealed record ServerCreated(
    Guid ServerId,
    Guid OwnerId,
    string Name,
    DateTimeOffset CreatedAt) : DomainEvent(OwnerId, CreatedAt);
