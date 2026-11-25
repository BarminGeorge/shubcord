using System.Text.Json;
using app.Application.Pagination;

namespace app.Application.Models;

public sealed record ServerJournalRecord(
    Guid Id,
    Guid ServerId,
    ServerEventType Type,
    Guid ActorId,
    DateTimeOffset OccurredAt,
    JsonElement? Payload = null,
    string? ActorDisplayName = null,
    string? ChannelName = null) : ICursorItem
{
    public DateTimeOffset CursorAt => OccurredAt;

    public Guid CursorId => Id;
}
