namespace app.Application.Contracts.Events;

public sealed record ServerCreated(
    Guid EventId,
    int EventVersion,
    DateTimeOffset OccurredAt,
    Guid ActorId,
    Guid ServerId,
    string Name,
    DateTimeOffset CreatedAt) : IntegrationEvent(EventId, EventVersion, OccurredAt, ActorId)
{
    public Guid? DefaultChannelId { get; init; }

    public string? ChannelName { get; init; }
}
