namespace app.Application.Models;

public sealed record UserServerRecord(
    Guid Id,
    string Name,
    DateTimeOffset JoinedAt,
    Guid OwnerId = default,
    DateTimeOffset CreatedAt = default);
