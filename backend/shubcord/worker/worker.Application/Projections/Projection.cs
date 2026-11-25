using worker.Domain.Memberships;
using worker.Domain.Messages;

namespace worker.Application.Projections;

public sealed record ChannelProjection(Guid Id, Guid ServerId, string Name, DateTimeOffset CreatedAt);

public sealed record MembershipProjection(
    Guid ServerId,
    Guid UserId,
    string? ServerName,
    string? DisplayName,
    bool IsOwner,
    bool IsMember,
    DateTimeOffset OccurredAt,
    Guid EventId)
{
    public MembershipState State => new(EventId, OccurredAt, IsMember);
}

public sealed record InviteProjection(
    Guid Id,
    Guid ServerId,
    Guid CreatedBy,
    string? CreatorDisplayName,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt);

public sealed record MessageProjection(
    Guid Id,
    Guid ServerId,
    Guid ChannelId,
    Guid AuthorId,
    string? AuthorDisplayName,
    string? Body,
    DateTimeOffset CreatedAt,
    DateTimeOffset? EditedAt,
    DateTimeOffset? DeletedAt,
    int Revision)
{
    public MessageState State => new(Revision, DeletedAt is not null);
}

public enum JournalEventType
{
    ServerCreated,
    ChannelCreated,
    InviteCreated,
    MemberJoined,
    MemberLeft,
    MessageEdited,
    MessageDeleted
}

public sealed record JournalEntry(
    Guid EventId,
    Guid ServerId,
    DateTimeOffset OccurredAt,
    JournalEventType Type,
    Guid ActorId,
    string? ActorDisplayName,
    Guid? ChannelId,
    string? ChannelName,
    JournalPayload Payload);
