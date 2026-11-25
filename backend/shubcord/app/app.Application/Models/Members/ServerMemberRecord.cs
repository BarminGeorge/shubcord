namespace app.Application.Models;

public sealed record ServerMemberRecord(
    Guid ServerId,
    Guid UserId,
    string DisplayName,
    bool IsOwner,
    DateTimeOffset JoinedAt);
