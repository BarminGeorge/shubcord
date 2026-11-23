namespace app.Application.Models;

public sealed record UserServerWithChannelsRecord(
    Guid Id,
    string Name,
    DateTimeOffset JoinedAt,
    Guid OwnerId,
    DateTimeOffset CreatedAt,
    IReadOnlyList<ServerChannelRecord> Channels);
