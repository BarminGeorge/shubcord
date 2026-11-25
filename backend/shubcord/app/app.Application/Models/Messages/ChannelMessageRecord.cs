using app.Application.Pagination;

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
    int Revision) : ICursorItem
{
    public DateTimeOffset CursorAt => CreatedAt;

    public Guid CursorId => Id;
}
