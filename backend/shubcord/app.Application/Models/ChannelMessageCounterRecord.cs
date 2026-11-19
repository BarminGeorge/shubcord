namespace app.Application.Models;

public sealed record ChannelMessageCounterRecord(
    Guid ChannelId,
    Guid ServerId,
    long TotalCount,
    long ActiveCount);
