namespace app.Application.Models;

public sealed record ServerChannelRecord(
    Guid Id,
    Guid ServerId,
    string Name,
    DateTimeOffset CreatedAt,
    long TotalCount = 0,
    long ActiveCount = 0);
