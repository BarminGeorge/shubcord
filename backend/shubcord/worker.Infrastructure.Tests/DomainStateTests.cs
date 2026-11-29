using NUnit.Framework;
using worker.Domain.Memberships;
using worker.Domain.Messages;

namespace worker.Infrastructure.Tests;

[TestFixture]
public class DomainStateTests
{
    [Test]
    public void MessageCounters_ChangeOnlyForNewerRevisions()
    {
        Assert.Multiple(() =>
        {
            Assert.That(MessageState.GetCounterChange(null, new(1, false)), Is.EqualTo(new CounterChange(1, 1)));
            Assert.That(MessageState.GetCounterChange(null, new(3, true)), Is.EqualTo(new CounterChange(1, 0)));
            Assert.That(MessageState.GetCounterChange(new(1, false), new(2, false)), Is.EqualTo(new CounterChange(0, 0)));
            Assert.That(MessageState.GetCounterChange(new(2, false), new(3, true)), Is.EqualTo(new CounterChange(0, -1)));
            Assert.That(MessageState.GetCounterChange(new(3, true), new(3, true)), Is.Null);
            Assert.That(MessageState.GetCounterChange(new(3, true), new(1, false)), Is.Null);
        });
    }

    [Test]
    public void Membership_UsesTimeThenPrefersLeaveAndBreaksTiesWithEventId()
    {
        var now = new DateTimeOffset(2026, 11, 23, 12, 0, 0, TimeSpan.Zero);
        var joined = new MembershipState(new Guid("00000000-0000-0000-0000-000000000002"), now, true);
        var left = new MembershipState(new Guid("00000000-0000-0000-0000-000000000001"), now, false);
        var olderJoin = joined with { EventId = Guid.NewGuid(), OccurredAt = now.AddSeconds(-1) };
        var rejoined = joined with { EventId = Guid.NewGuid(), OccurredAt = now.AddSeconds(1) };
        var otherJoin = joined with { EventId = left.EventId };

        Assert.Multiple(() =>
        {
            Assert.That(left.ShouldApplyAfter(null), Is.True);
            Assert.That(left.ShouldApplyAfter(joined), Is.True);
            Assert.That(joined.ShouldApplyAfter(left), Is.False);
            Assert.That(olderJoin.ShouldApplyAfter(left), Is.False);
            Assert.That(rejoined.ShouldApplyAfter(left), Is.True);
            Assert.That(joined.ShouldApplyAfter(otherJoin), Is.True);
            Assert.That((joined with { OccurredAt = now.AddTicks(1) }).ShouldApplyAfter(joined), Is.False);
        });
    }
}
