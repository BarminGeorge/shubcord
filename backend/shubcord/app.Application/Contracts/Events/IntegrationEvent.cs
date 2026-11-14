namespace app.Application.Contracts.Events;

public abstract record IntegrationEvent(
    Guid EventId,
    int EventVersion,
    DateTimeOffset OccurredAt,
    Guid ActorId);
