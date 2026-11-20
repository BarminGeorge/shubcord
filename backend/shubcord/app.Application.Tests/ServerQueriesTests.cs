using app.Application.Abstractions;
using app.Application.Abstractions.Repositories.Read;
using app.Application.Abstractions.Repositories.Write;
using app.Application.Models;
using app.Application.Queries;
using app.Application.Services;
using app.Domain.Errors;
using app.Domain.Servers;
using FakeItEasy;
using NUnit.Framework;

namespace app.Application.Tests;

[TestFixture]
public class ServerQueriesTests
{
    private IServerRepository _servers = null!;
    private IUserServerReadRepository _userServers = null!;
    private IServerMemberReadRepository _memberReads = null!;
    private IServerJournalReadRepository _journal = null!;
    private IServerChannelReadRepository _channelReads = null!;
    private IAccessService _access = null!;
    private ICurrentUser _currentUser = null!;
    private ServerQueries _queries = null!;

    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _serverId = Guid.NewGuid();
    private readonly DateTimeOffset _now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [SetUp]
    public void SetUp()
    {
        _servers = A.Fake<IServerRepository>();
        _userServers = A.Fake<IUserServerReadRepository>();
        _memberReads = A.Fake<IServerMemberReadRepository>();
        _journal = A.Fake<IServerJournalReadRepository>();
        _channelReads = A.Fake<IServerChannelReadRepository>();
        _currentUser = A.Fake<ICurrentUser>();

        A.CallTo(() => _currentUser.UserId).Returns(_userId);

        _access = new AccessService(
            _servers,
            A.Fake<IChannelRepository>(),
            A.Fake<IMessageRepository>(),
            _currentUser);
        _queries = new ServerQueries(
            _userServers,
            _memberReads,
            _journal,
            _channelReads,
            _access,
            _currentUser);
    }

    [Test]
    public async Task GetMineAsync_ReturnsUserServersFromReadRepository()
    {
        var records = new List<UserServerRecord>
        {
            new(_serverId, "Server 1", _now)
        };
        A.CallTo(() => _userServers.GetByUserIdAsync(_userId, A<CancellationToken>._)).Returns(records);

        var result = await _queries.GetMineAsync(CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Count, Is.EqualTo(1));
        Assert.That(result.Value[0].Name, Is.EqualTo("Server 1"));
    }

    [Test]
    public async Task GetMineWithChannelsAsync_ReturnsServersWithChannels()
    {
        var records = new List<UserServerRecord>
        {
            new(_serverId, "Server 1", _now)
        };
        var channels = new List<ServerChannelRecord>
        {
            new(Guid.NewGuid(), _serverId, "general", _now)
        };

        A.CallTo(() => _userServers.GetByUserIdAsync(_userId, A<CancellationToken>._)).Returns(records);
        A.CallTo(() => _channelReads.GetByServerIdsAsync(
                A<IReadOnlyList<Guid>>._, A<CancellationToken>._))
            .Returns(channels);

        var result = await _queries.GetMineWithChannelsAsync(CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Count, Is.EqualTo(1));
        Assert.That(result.Value[0].Channels.Count, Is.EqualTo(1));
        A.CallTo(() => _channelReads.GetByServerIdsAsync(
                A<IReadOnlyList<Guid>>._, A<CancellationToken>._))
            .MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task GetMembersAsync_WhenUserIsNotMember_ReturnsMembershipRequired()
    {
        var server = Server.Create(_serverId, Guid.NewGuid(), "Server", Guid.NewGuid(), _now).Server;
        A.CallTo(() => _servers.GetWithMembershipAsync(_serverId, _userId, A<CancellationToken>._))
            .Returns(new ServerMembership(server, null));

        var result = await _queries.GetMembersAsync(_serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MembershipRequired));
    }

    [Test]
    public async Task GetJournalAsync_WhenUserIsMember_ReturnsJournal()
    {
        var server = Server.Create(_serverId, Guid.NewGuid(), "Server", Guid.NewGuid(), _now).Server;
        var member = ServerMember.Create(_serverId, _userId, _now);
        var records = new List<ServerJournalRecord>
        {
            new(Guid.NewGuid(), _serverId, ServerEventType.ServerCreated, _userId, _now)
        };

        A.CallTo(() => _servers.GetWithMembershipAsync(_serverId, _userId, A<CancellationToken>._))
            .Returns(new ServerMembership(server, member));
        A.CallTo(() => _journal.GetByServerIdAsync(_serverId, A<CancellationToken>._)).Returns(records);

        var result = await _queries.GetJournalAsync(_serverId, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Count, Is.EqualTo(1));
        Assert.That(result.Value[0].Type, Is.EqualTo(ServerEventType.ServerCreated));
    }
}
