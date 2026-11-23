namespace app.Application.Contracts.Events;

public sealed record MemberLeft(
    Guid EventId,
    int EventVersion,
    DateTimeOffset OccurredAt,
    Guid ActorId,
    Guid ServerId) : IntegrationEvent(EventId, EventVersion, OccurredAt, ActorId);
