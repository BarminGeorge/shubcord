using app.Domain.Common;

namespace app.Domain.Events;

public sealed record MessageEdited(
    Guid MessageId,
    Guid ServerId,
    Guid ChannelId,
    Guid AuthorId,
    string IdempotencyKey,
    string Body,
    DateTimeOffset CreatedAt,
    DateTimeOffset EditedAt,
    DateTimeOffset? DeletedAt,
    int Revision) : DomainEvent(AuthorId, EditedAt);
