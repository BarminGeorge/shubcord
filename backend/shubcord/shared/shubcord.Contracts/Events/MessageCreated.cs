namespace app.Application.Contracts.Events;

public sealed record MessageCreated(
    Guid EventId,
    int EventVersion,
    DateTimeOffset OccurredAt,
    Guid ActorId,
    Guid MessageId,
    Guid ServerId,
    Guid ChannelId,
    Guid AuthorId,
    string Body,
    DateTimeOffset CreatedAt,
    DateTimeOffset? EditedAt,
    DateTimeOffset? DeletedAt,
    int Revision) : IntegrationEvent(EventId, EventVersion, OccurredAt, ActorId)
{
    public string? AuthorDisplayName { get; init; }

    public string? ChannelName { get; init; }
}
