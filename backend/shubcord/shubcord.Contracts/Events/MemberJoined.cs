namespace app.Application.Contracts.Events;

public sealed record MemberJoined(
    Guid EventId,
    int EventVersion,
    DateTimeOffset OccurredAt,
    Guid ActorId,
    Guid ServerId,
    string? InviteCode,
    DateTimeOffset JoinedAt) : IntegrationEvent(EventId, EventVersion, OccurredAt, ActorId)
{
    public string? ServerName { get; init; }

    public string? UserDisplayName { get; init; }
}
