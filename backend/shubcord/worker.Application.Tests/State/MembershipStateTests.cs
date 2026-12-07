using worker.Application.State;

namespace worker.Application.Tests.State;

[TestFixture]
public class MembershipStateTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 23, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public void FirstEventAlwaysApplies()
    {
        Assert.That(new MembershipState(Guid.NewGuid(), Now, true).ShouldApplyAfter(null), Is.True);
    }

    [Test]
    public void SameEventIsIgnored()
    {
        var eventId = Guid.NewGuid();
        var state = new MembershipState(eventId, Now, true);

        Assert.That(state.ShouldApplyAfter(state), Is.False);
    }

    [Test]
    public void NewerTimestampWins()
    {
        var joined = new MembershipState(Guid.NewGuid(), Now, true);
        var left = new MembershipState(Guid.NewGuid(), Now.AddSeconds(1), false);

        Assert.Multiple(() =>
        {
            Assert.That(left.ShouldApplyAfter(joined), Is.True);
            Assert.That(joined.ShouldApplyAfter(left), Is.False);
        });
    }

    [Test]
    public void OlderTimestampIsIgnored()
    {
        var current = new MembershipState(Guid.NewGuid(), Now, false);
        var staleJoin = new MembershipState(Guid.NewGuid(), Now.AddSeconds(-1), true);

        Assert.That(staleJoin.ShouldApplyAfter(current), Is.False);
    }

    [Test]
    public void LeaveWinsWhenTimestampsMatch()
    {
        var joined = new MembershipState(new Guid("00000000-0000-0000-0000-000000000002"), Now, true);
        var left = new MembershipState(new Guid("00000000-0000-0000-0000-000000000001"), Now, false);

        Assert.Multiple(() =>
        {
            Assert.That(left.ShouldApplyAfter(joined), Is.True);
            Assert.That(joined.ShouldApplyAfter(left), Is.False);
        });
    }

    [Test]
    public void SameMembershipBreaksTiesWithEventId()
    {
        var first = new MembershipState(new Guid("00000000-0000-0000-0000-000000000001"), Now, true);
        var second = new MembershipState(new Guid("00000000-0000-0000-0000-000000000002"), Now, true);

        Assert.Multiple(() =>
        {
            Assert.That(second.ShouldApplyAfter(first), Is.True);
            Assert.That(first.ShouldApplyAfter(second), Is.False);
        });
    }

    [Test]
    public void TimestampsAreComparedAtDatabasePrecision()
    {
        var current = new MembershipState(Guid.NewGuid(), Now, false);
        var joinWithSubMicrosecondDifference = new MembershipState(Guid.NewGuid(), Now.AddTicks(1), true);

        Assert.That(joinWithSubMicrosecondDifference.ShouldApplyAfter(current), Is.False);
    }
}
