using app.Application.Abstractions;
using app.Application.Abstractions.Repositories;
using app.Application.Abstractions.Services;
using app.Application.Services;
using app.Domain.Channels;
using app.Domain.Errors;
using app.Domain.Servers;
using FakeItEasy;
using NUnit.Framework;

namespace app.Application.Tests;

[TestFixture]
public class ChannelServiceTests
{
    private IServerRepository _servers = null!;
    private IServerMemberRepository _members = null!;
    private IChannelRepository _channels = null!;
    private IAccessService _access = null!;
    private ICurrentUser _currentUser = null!;
    private TimeProvider _timeProvider = null!;
    private IUnitOfWork _unitOfWork = null!;
    private ChannelService _service = null!;

    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _serverId = Guid.NewGuid();
    private readonly DateTimeOffset _now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [SetUp]
    public void SetUp()
    {
        _servers = A.Fake<IServerRepository>();
        _members = A.Fake<IServerMemberRepository>();
        _channels = A.Fake<IChannelRepository>();
        _currentUser = A.Fake<ICurrentUser>();
        _timeProvider = A.Fake<TimeProvider>();
        _unitOfWork = A.Fake<IUnitOfWork>();

        A.CallTo(() => _currentUser.UserId).Returns(_userId);
        A.CallTo(() => _timeProvider.GetUtcNow()).Returns(_now);

        _access = new AccessService(_members, _currentUser);
        _service = new ChannelService(_servers, _channels, _access, _currentUser, _timeProvider, _unitOfWork);
    }

    [Test]
    public async Task CreateAsync_WhenCallerIsNotOwner_ReturnsOwnerRequired()
    {
        var ownerId = Guid.NewGuid();
        var server = Server.Create(_serverId, ownerId, "Server", Guid.NewGuid(), _now).Server;
        A.CallTo(() => _servers.GetByIdAsync(_serverId, A<CancellationToken>._)).Returns(server);

        var result = await _service.CreateAsync(_serverId, "new-channel", CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.OwnerRequired));
        A.CallTo(() => _channels.Add(A<Channel>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task CreateAsync_WhenChannelNameTaken_ReturnsChannelNameTaken()
    {
        var server = Server.Create(_serverId, _userId, "Server", Guid.NewGuid(), _now).Server;
        A.CallTo(() => _servers.GetByIdAsync(_serverId, A<CancellationToken>._)).Returns(server);
        A.CallTo(() => _channels.NameExistsAsync(_serverId, "general", A<CancellationToken>._)).Returns(true);

        var result = await _service.CreateAsync(_serverId, "general", CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.ChannelNameTaken));
        A.CallTo(() => _channels.Add(A<Channel>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task CreateAsync_WhenValid_CreatesAndSaves()
    {
        var server = Server.Create(_serverId, _userId, "Server", Guid.NewGuid(), _now).Server;
        A.CallTo(() => _servers.GetByIdAsync(_serverId, A<CancellationToken>._)).Returns(server);
        A.CallTo(() => _channels.NameExistsAsync(_serverId, "random", A<CancellationToken>._)).Returns(false);

        var result = await _service.CreateAsync(_serverId, "random", CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Name, Is.EqualTo("random"));
        A.CallTo(() => _channels.Add(A<Channel>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => _unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task GetAsync_WhenCallerIsNotMember_ReturnsMembershipRequired()
    {
        var server = Server.Create(_serverId, Guid.NewGuid(), "Server", Guid.NewGuid(), _now).Server;
        A.CallTo(() => _servers.GetByIdAsync(_serverId, A<CancellationToken>._)).Returns(server);
        A.CallTo(() => _members.IsMemberAsync(_serverId, _userId, A<CancellationToken>._)).Returns(false);

        var result = await _service.GetAsync(_serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MembershipRequired));
    }

    [Test]
    public async Task GetAsync_WhenCallerIsMember_ReturnsChannels()
    {
        var server = Server.Create(_serverId, Guid.NewGuid(), "Server", Guid.NewGuid(), _now).Server;
        var channel = Channel.Create(Guid.NewGuid(), _serverId, "general", _userId, _now);
        A.CallTo(() => _servers.GetByIdAsync(_serverId, A<CancellationToken>._)).Returns(server);
        A.CallTo(() => _members.IsMemberAsync(_serverId, _userId, A<CancellationToken>._)).Returns(true);
        A.CallTo(() => _channels.GetByServerIdAsync(_serverId, A<CancellationToken>._)).Returns(new List<Channel> { channel });

        var result = await _service.GetAsync(_serverId, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Count, Is.EqualTo(1));
    }
}
