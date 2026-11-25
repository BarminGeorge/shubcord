using worker.Application.Projections;
using worker.Infrastructure.Persistence;

namespace worker.Infrastructure.Tests;

[TestFixture]
public class ProjectionWriterMappingTests
{
    [TestCase(JournalEventType.ServerCreated, "server_created")]
    [TestCase(JournalEventType.ChannelCreated, "channel_created")]
    [TestCase(JournalEventType.InviteCreated, "invite_created")]
    [TestCase(JournalEventType.MemberJoined, "member_joined")]
    [TestCase(JournalEventType.MemberLeft, "member_left")]
    [TestCase(JournalEventType.MessageEdited, "message_edited")]
    [TestCase(JournalEventType.MessageDeleted, "message_deleted")]
    public void ToDatabaseValue_MapsEveryJournalEventType(JournalEventType type, string expected)
    {
        Assert.That(PostgresProjectionWriter.ToDatabaseValue(type), Is.EqualTo(expected));
    }

    [Test]
    public void ToDatabaseValue_RejectsUndefinedValue()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => PostgresProjectionWriter.ToDatabaseValue((JournalEventType)999));
    }
}
