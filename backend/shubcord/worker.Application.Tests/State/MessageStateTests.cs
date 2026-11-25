using worker.Application.State;

namespace worker.Application.Tests.State;

[TestFixture]
public class MessageStateTests
{
    [Test]
    public void FirstActiveMessageIsCountedAsTotalAndActive()
    {
        Assert.That(MessageState.GetCounterChange(null, new MessageState(1, false)),
            Is.EqualTo(new CounterChange(1, 1)));
    }

    [Test]
    public void FirstDeletedMessageIsCountedAsTotalOnly()
    {
        Assert.That(MessageState.GetCounterChange(null, new MessageState(3, true)),
            Is.EqualTo(new CounterChange(1, 0)));
    }

    [Test]
    public void NewerEditDoesNotChangeCounters()
    {
        Assert.That(MessageState.GetCounterChange(new MessageState(1, false), new MessageState(2, false)),
            Is.EqualTo(new CounterChange(0, 0)));
    }

    [Test]
    public void NewerDeleteDecrementsActiveCount()
    {
        Assert.That(MessageState.GetCounterChange(new MessageState(2, false), new MessageState(3, true)),
            Is.EqualTo(new CounterChange(0, -1)));
    }

    [Test]
    public void RepeatedDeleteDoesNotDecrementActiveCountTwice()
    {
        Assert.That(MessageState.GetCounterChange(new MessageState(3, true), new MessageState(4, true)),
            Is.EqualTo(new CounterChange(0, 0)));
    }

    [Test]
    public void DuplicateAndOlderRevisionsAreIgnored()
    {
        Assert.Multiple(() =>
        {
            Assert.That(MessageState.GetCounterChange(new MessageState(3, true), new MessageState(3, true)), Is.Null);
            Assert.That(MessageState.GetCounterChange(new MessageState(3, true), new MessageState(1, false)), Is.Null);
        });
    }
}
