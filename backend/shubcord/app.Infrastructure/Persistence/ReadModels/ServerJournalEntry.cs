using app.Application.Models;

namespace app.Infrastructure.Persistence.ReadModels;

internal sealed class ServerJournalEntry
{
    public Guid EventId { get; set; }

    public Guid ServerId { get; set; }

    public DateTimeOffset OccurredAt { get; set; }

    public ServerEventType Type { get; set; }

    public Guid ActorId { get; set; }

    public string? ActorDisplayName { get; set; }

    public Guid? ChannelId { get; set; }

    public string? ChannelName { get; set; }

    public string Payload { get; set; } = string.Empty;
}
