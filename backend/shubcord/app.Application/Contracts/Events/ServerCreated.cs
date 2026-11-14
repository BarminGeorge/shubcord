namespace app.Application.Contracts.Events;

public sealed record ServerCreated(
    Guid EventId,
    int EventVersion,
    DateTimeOffset OccurredAt,
    Guid ActorId,
    Guid ServerId,
    Guid OwnerId,
    string Name,
    DateTimeOffset CreatedAt) : IntegrationEvent(EventId, EventVersion, OccurredAt, ActorId);
