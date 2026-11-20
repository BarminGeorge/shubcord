using app.Application.Abstractions;
using app.Application.Abstractions.Repositories.Write;
using app.Application.Commands;
using app.Application.Models;
using app.Application.Services;
using app.Domain.Channels;
using app.Domain.Errors;
using app.Domain.Servers;
using FakeItEasy;
using NUnit.Framework;

namespace app.Application.Tests;

[TestFixture]
public class ServerCommandsTests
{
    private IServerRepository _servers = null!;
    private IServerMemberRepository _members = null!;
    private IChannelRepository _channels = null!;
    private IAccessService _access = null!;
    private ICurrentUser _currentUser = null!;
    private TimeProvider _timeProvider = null!;
    private IUnitOfWork _unitOfWork = null!;
    private ServerCommands _commands = null!;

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

        _access = new AccessService(
            _servers,
            A.Fake<IChannelRepository>(),
            A.Fake<IMessageRepository>(),
            _currentUser);
        _commands = new ServerCommands(
            _servers,
            _members,
            _channels,
            _access,
            _currentUser,
            _timeProvider,
            _unitOfWork);
    }

    [Test]
    public async Task CreateAsync_CreatesServerMemberAndChannel_AndSaves()
    {
        var result = await _commands.CreateAsync("My Server", CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.OwnerId, Is.EqualTo(_userId));
        Assert.That(result.Value.Name, Is.EqualTo("My Server"));

        A.CallTo(() => _servers.Add(A<Server>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => _members.Add(A<ServerMember>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => _channels.Add(A<Channel>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => _unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task CreateAsync_WhenNameIsEmpty_ReturnsValidationError()
    {
        var result = await _commands.CreateAsync("   ", CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.ServerNameInvalid));
        A.CallTo(() => _unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task LeaveAsync_WhenOwnerTriesToLeave_ReturnsOwnerCannotLeave()
    {
        var server = Server.Create(_serverId, _userId, "Owner Server", Guid.NewGuid(), _now).Server;
        var member = ServerMember.Create(_serverId, _userId, _now);

        A.CallTo(() => _servers.GetWithMembershipAsync(_serverId, _userId, A<CancellationToken>._))
            .Returns(new ServerMembership(server, member));

        var result = await _commands.LeaveAsync(_serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.OwnerCannotLeave));
        A.CallTo(() => _members.Remove(A<ServerMember>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task LeaveAsync_WhenMemberLeaves_RemovesAndSaves()
    {
        var ownerId = Guid.NewGuid();
        var server = Server.Create(_serverId, ownerId, "Server", Guid.NewGuid(), _now).Server;
        var member = ServerMember.Create(_serverId, _userId, _now);

        A.CallTo(() => _servers.GetWithMembershipAsync(_serverId, _userId, A<CancellationToken>._))
            .Returns(new ServerMembership(server, member));

        var result = await _commands.LeaveAsync(_serverId, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        A.CallTo(() => _members.Remove(member)).MustHaveHappenedOnceExactly();
        A.CallTo(() => _unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustHaveHappenedOnceExactly();
    }
}
