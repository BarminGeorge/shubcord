namespace app.Application.Contracts.Events;

public sealed record MessageDeleted(
    Guid EventId,
    int EventVersion,
    DateTimeOffset OccurredAt,
    Guid ActorId,
    Guid MessageId,
    Guid ServerId,
    Guid ChannelId,
    DateTimeOffset CreatedAt,
    DateTimeOffset? EditedAt,
    DateTimeOffset DeletedAt,
    int Revision) : IntegrationEvent(EventId, EventVersion, OccurredAt, ActorId)
{
    public string? AuthorDisplayName { get; init; }

    public string? ChannelName { get; init; }
}
