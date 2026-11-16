namespace app.Application.Contracts.Events;

public sealed record ChannelCreated(
    Guid EventId,
    int EventVersion,
    DateTimeOffset OccurredAt,
    Guid ActorId,
    Guid ChannelId,
    Guid ServerId,
    string Name,
    Guid CreatedBy,
    DateTimeOffset CreatedAt) : IntegrationEvent(EventId, EventVersion, OccurredAt, ActorId);
