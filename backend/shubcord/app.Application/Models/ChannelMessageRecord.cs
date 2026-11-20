namespace app.Application.Models;

public sealed record ChannelMessageRecord(
    Guid Id,
    Guid ChannelId,
    Guid ServerId,
    Guid AuthorId,
    string? AuthorDisplayName,
    string? Body,
    DateTimeOffset CreatedAt,
    DateTimeOffset? EditedAt,
    DateTimeOffset? DeletedAt,
    int Revision);
