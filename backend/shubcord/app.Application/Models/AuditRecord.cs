using System.Text.Json;

namespace app.Application.Models;

public sealed record AuditRecord(
    Guid Id,
    Guid ServerId,
    ServerEventType Type,
    Guid ActorId,
    DateTimeOffset OccurredAt,
    JsonElement? Payload = null);
