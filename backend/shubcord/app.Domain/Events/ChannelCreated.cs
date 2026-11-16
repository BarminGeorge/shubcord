using app.Domain.Common;

namespace app.Domain.Events;

public sealed record ChannelCreated(
    Guid ChannelId,
    Guid ServerId,
    string Name,
    Guid CreatedBy,
    DateTimeOffset CreatedAt) : DomainEvent(CreatedBy, CreatedAt);
