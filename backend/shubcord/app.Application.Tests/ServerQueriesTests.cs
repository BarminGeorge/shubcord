using app.Application.Abstractions;
using app.Application.Abstractions.Repositories.Read;
using app.Application.Errors;
using app.Application.Models;
using app.Application.Pagination;
using app.Application.Queries;
using app.Domain.Errors;
using FakeItEasy;
using FluentResults;
using NUnit.Framework;

namespace app.Application.Tests;

[TestFixture]
public class ServerQueriesTests
{
    private IUserServerReadRepository userServers = null!;
    private IServerMemberReadRepository memberReads = null!;
    private IServerJournalReadRepository journal = null!;
    private IServerChannelReadRepository channelReads = null!;
    private IAccessService access = null!;
    private ICurrentUserProfile currentUser = null!;
    private readonly ICursorCodec cursorCodec = new CursorCodec();
    private ServerQueries queries = null!;

    private readonly Guid userId = Guid.NewGuid();
    private readonly Guid serverId = Guid.NewGuid();
    private readonly DateTimeOffset now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [SetUp]
    public void SetUp()
    {
        userServers = A.Fake<IUserServerReadRepository>();
        memberReads = A.Fake<IServerMemberReadRepository>();
        journal = A.Fake<IServerJournalReadRepository>();
        channelReads = A.Fake<IServerChannelReadRepository>();
        access = A.Fake<IAccessService>();
        currentUser = new StubCurrentUserProfile(userId);

        queries = new ServerQueries(
            userServers,
            memberReads,
            journal,
            channelReads,
            access,
            currentUser,
            new CursorPageReader(cursorCodec));
    }

    [Test]
    public async Task GetMineWithChannelsAsync_WhenCurrentUserFails_ReturnsUserError()
    {
        var failingQueries = new ServerQueries(
            userServers,
            memberReads,
            journal,
            channelReads,
            access,
            StubCurrentUserProfile.Failed(ApplicationErrors.UserProfileCreationConflict),
            new CursorPageReader(cursorCodec));

        var result = await failingQueries.GetMineWithChannelsAsync(CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.UserProfileCreationConflict));
    }

    [Test]
    public async Task GetMineWithChannelsAsync_ReturnsServersWithChannels()
    {
        var records = new List<UserServerRecord>
        {
            new(serverId, "Server 1", now, userId, now)
        };
        var channels = new List<ServerChannelRecord>
        {
            new(Guid.NewGuid(), serverId, "general", now)
        };

        A.CallTo(() => userServers.GetByUserIdAsync(userId, A<CancellationToken>._)).Returns(records);
        A.CallTo(() => channelReads.GetByServerIdsAsync(
                A<IReadOnlyList<Guid>>._, A<CancellationToken>._))
            .Returns(channels);

        var result = await queries.GetMineWithChannelsAsync(CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value, Has.Count.EqualTo(1));
        Assert.That(result.Value[0].Channels, Has.Count.EqualTo(1));
        A.CallTo(() => channelReads.GetByServerIdsAsync(
                A<IReadOnlyList<Guid>>._, A<CancellationToken>._))
            .MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task GetMembersAsync_WhenUserIsNotMember_ReturnsMembershipRequired()
    {
        A.CallTo(() => access.EnsureMemberAsync(serverId, A<CancellationToken>._))
            .Returns(Result.Fail(DomainErrors.MembershipRequired));

        var result = await queries.GetMembersAsync(serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MembershipRequired));
    }

    [Test]
    public async Task GetMembersAsync_WhenUserIsMember_ReturnsMembers()
    {
        var member = new ServerMemberRecord(serverId, userId, "User", true, now);
        A.CallTo(() => access.EnsureMemberAsync(serverId, A<CancellationToken>._))
            .Returns(Result.Ok());
        A.CallTo(() => memberReads.GetByServerIdAsync(serverId, A<CancellationToken>._))
            .Returns([member]);

        var result = await queries.GetMembersAsync(serverId, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value, Has.Count.EqualTo(1));
        Assert.That(result.Value[0], Is.EqualTo(member));
    }

    [Test]
    public async Task GetJournalAsync_WhenUserIsNotMember_ReturnsMembershipRequired()
    {
        A.CallTo(() => access.EnsureMemberAsync(serverId, A<CancellationToken>._))
            .Returns(Result.Fail(DomainErrors.MembershipRequired));

        var result = await queries.GetJournalAsync(serverId, null, 50, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MembershipRequired));
    }

    [Test]
    public async Task GetJournalAsync_WhenUserIsMember_ReturnsJournal()
    {
        var record = new ServerJournalRecord(
            Guid.NewGuid(),
            serverId,
            ServerEventType.ServerCreated,
            userId,
            now);

        A.CallTo(() => access.EnsureMemberAsync(serverId, A<CancellationToken>._))
            .Returns(Result.Ok());
        A.CallTo(() => journal.GetByServerIdAsync(
                serverId,
                A<CursorPageQuery>._))
            .Returns([record]);

        var result = await queries.GetJournalAsync(serverId, null, 50, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Items, Has.Count.EqualTo(1));
        Assert.That(result.Value.Items[0].Type, Is.EqualTo(ServerEventType.ServerCreated));
        Assert.That(result.Value.Items[0].CursorAt, Is.EqualTo(now));
        Assert.That(result.Value.Items[0].CursorId, Is.EqualTo(record.Id));
    }

    [Test]
    public async Task GetJournalAsync_WhenCursorIsInvalid_ReturnsValidationError()
    {
        A.CallTo(() => access.EnsureMemberAsync(serverId, A<CancellationToken>._))
            .Returns(Result.Ok());

        var result = await queries.GetJournalAsync(serverId, "not-a-cursor", 50, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.InvalidCursor));
    }
}
