namespace app.Application.Contracts.Events;

public sealed record MemberJoined(
    Guid EventId,
    int EventVersion,
    DateTimeOffset OccurredAt,
    Guid ActorId,
    Guid ServerId,
    Guid UserId,
    string? InviteCode,
    DateTimeOffset JoinedAt) : IntegrationEvent(EventId, EventVersion, OccurredAt, ActorId);
