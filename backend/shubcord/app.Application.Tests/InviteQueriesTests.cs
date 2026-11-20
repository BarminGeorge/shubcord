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
public class InviteQueriesTests
{
    private IServerRepository _servers = null!;
    private IServerInviteReadRepository _inviteReads = null!;
    private IAccessService _access = null!;
    private ICurrentUser _currentUser = null!;
    private InviteQueries _queries = null!;

    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _serverId = Guid.NewGuid();
    private readonly DateTimeOffset _now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [SetUp]
    public void SetUp()
    {
        _servers = A.Fake<IServerRepository>();
        _inviteReads = A.Fake<IServerInviteReadRepository>();
        _currentUser = A.Fake<ICurrentUser>();

        A.CallTo(() => _currentUser.UserId).Returns(_userId);

        _access = new AccessService(
            _servers,
            A.Fake<IChannelRepository>(),
            A.Fake<IMessageRepository>(),
            _currentUser);
        _queries = new InviteQueries(_inviteReads, _access);
    }

    [Test]
    public async Task GetByServerIdAsync_WhenCallerIsNotOwner_ReturnsOwnerRequired()
    {
        var server = Server.Create(_serverId, Guid.NewGuid(), "Server", Guid.NewGuid(), _now).Server;
        A.CallTo(() => _servers.GetByIdAsync(_serverId, A<CancellationToken>._)).Returns(server);

        var result = await _queries.GetByServerIdAsync(_serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.OwnerRequired));
    }

    [Test]
    public async Task GetByServerIdAsync_WhenCallerIsOwner_ReturnsInvites()
    {
        var server = Server.Create(_serverId, _userId, "Server", Guid.NewGuid(), _now).Server;
        var invite = new ServerInviteRecord(Guid.NewGuid(), _serverId, _userId, "User", _now, _now.AddDays(7));
        A.CallTo(() => _servers.GetByIdAsync(_serverId, A<CancellationToken>._)).Returns(server);
        A.CallTo(() => _inviteReads.GetByServerIdAsync(_serverId, A<CancellationToken>._)).Returns(new List<ServerInviteRecord> { invite });

        var result = await _queries.GetByServerIdAsync(_serverId, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Count, Is.EqualTo(1));
    }
}
