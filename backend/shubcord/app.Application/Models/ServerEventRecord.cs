namespace app.Application.Models;

public sealed record ServerEventRecord(
    Guid EventId,
    Guid ServerId,
    DateTimeOffset OccurredAt,
    ServerEventType Type,
    Guid ActorId,
    Guid? ChannelId,
    string Payload);
