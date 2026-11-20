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
public class ChannelQueriesTests
{
    private IServerRepository _servers = null!;
    private IServerChannelReadRepository _channelReads = null!;
    private IAccessService _access = null!;
    private ICurrentUser _currentUser = null!;
    private ChannelQueries _queries = null!;

    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _serverId = Guid.NewGuid();
    private readonly DateTimeOffset _now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [SetUp]
    public void SetUp()
    {
        _servers = A.Fake<IServerRepository>();
        _channelReads = A.Fake<IServerChannelReadRepository>();
        _currentUser = A.Fake<ICurrentUser>();

        A.CallTo(() => _currentUser.UserId).Returns(_userId);

        _access = new AccessService(
            _servers,
            A.Fake<IChannelRepository>(),
            A.Fake<IMessageRepository>(),
            _currentUser);
        _queries = new ChannelQueries(_channelReads, _access);
    }

    [Test]
    public async Task GetByServerIdAsync_WhenCallerIsNotMember_ReturnsMembershipRequired()
    {
        var server = Server.Create(_serverId, Guid.NewGuid(), "Server", Guid.NewGuid(), _now).Server;
        A.CallTo(() => _servers.GetWithMembershipAsync(_serverId, _userId, A<CancellationToken>._))
            .Returns(new ServerMembership(server, null));

        var result = await _queries.GetByServerIdAsync(_serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MembershipRequired));
    }

    [Test]
    public async Task GetByServerIdAsync_WhenServerNotFound_ReturnsResourceNotFound()
    {
        A.CallTo(() => _servers.GetWithMembershipAsync(_serverId, _userId, A<CancellationToken>._))
            .Returns((ServerMembership?)null);

        var result = await _queries.GetByServerIdAsync(_serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.ResourceNotFound));
    }

    [Test]
    public async Task GetByServerIdAsync_WhenCallerIsMember_ReturnsChannels()
    {
        var server = Server.Create(_serverId, Guid.NewGuid(), "Server", Guid.NewGuid(), _now).Server;
        var member = ServerMember.Create(_serverId, _userId, _now);
        var channel = new ServerChannelRecord(Guid.NewGuid(), _serverId, "general", _now);

        A.CallTo(() => _servers.GetWithMembershipAsync(_serverId, _userId, A<CancellationToken>._))
            .Returns(new ServerMembership(server, member));
        A.CallTo(() => _channelReads.GetByServerIdAsync(_serverId, A<CancellationToken>._))
            .Returns(new List<ServerChannelRecord> { channel });

        var result = await _queries.GetByServerIdAsync(_serverId, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Count, Is.EqualTo(1));
    }
}
