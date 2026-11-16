namespace app.Application.Contracts.Events;

public sealed record InviteCreated(
    Guid EventId,
    int EventVersion,
    DateTimeOffset OccurredAt,
    Guid ActorId,
    Guid InviteId,
    Guid ServerId,
    Guid CreatedBy,
    string Code,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt) : IntegrationEvent(EventId, EventVersion, OccurredAt, ActorId);
