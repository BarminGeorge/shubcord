using app.Domain.Common;

namespace app.Domain.Events;

public sealed record MessageCreated(
    Guid MessageId,
    Guid ServerId,
    Guid ChannelId,
    Guid AuthorId,
    string Body,
    DateTimeOffset CreatedAt,
    DateTimeOffset? EditedAt,
    DateTimeOffset? DeletedAt,
    int Revision) : DomainEvent(AuthorId, CreatedAt);
