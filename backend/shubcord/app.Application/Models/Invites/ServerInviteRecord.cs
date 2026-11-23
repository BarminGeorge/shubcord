namespace app.Application.Models;

public sealed record ServerInviteRecord(
    Guid Id,
    Guid ServerId,
    Guid CreatedBy,
    string? CreatorDisplayName,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt);
