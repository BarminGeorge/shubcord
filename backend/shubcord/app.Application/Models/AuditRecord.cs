namespace app.Application.Models;

public sealed record AuditRecord(
    Guid Id,
    Guid ServerId,
    string Type,
    Guid ActorId,
    DateTimeOffset OccurredAt);
