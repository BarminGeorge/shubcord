namespace worker.Domain.Memberships;

public sealed record MembershipState(Guid EventId, DateTimeOffset OccurredAt, bool IsMember)
{
    public bool ShouldApplyAfter(MembershipState? previous)
    {
        if (previous is null)
            return true;

        if (EventId == previous.EventId)
            return false;

        // PostgreSQL timestamps have microsecond precision.
        var timeOrder = (OccurredAt.UtcTicks / 10).CompareTo(previous.OccurredAt.UtcTicks / 10);
        if (timeOrder != 0)
            return timeOrder > 0;

        if (IsMember != previous.IsMember)
            return !IsMember;

        return EventId.CompareTo(previous.EventId) > 0;
    }
}
