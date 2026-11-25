namespace worker.Application.Projections;

public abstract record JournalPayload;

public sealed record NameJournalPayload(string Name) : JournalPayload;

public sealed record InviteJournalPayload(string Code, DateTimeOffset ExpiresAt) : JournalPayload;

public sealed record MemberJoinedJournalPayload(string? InviteCode) : JournalPayload;

public sealed record EmptyJournalPayload : JournalPayload;

public sealed record MessageRevisionJournalPayload(Guid MessageId, int Revision) : JournalPayload;
