using app.Application.Abstractions;
using app.Application.Abstractions.Repositories.Write;
using app.Application.Models;
using app.Application.Services;
using app.Domain.Errors;
using app.Domain.Messages;
using app.Domain.Servers;
using FakeItEasy;
using NUnit.Framework;

namespace app.Application.Tests;

[TestFixture]
public class AccessServiceTests
{
    private IServerRepository _servers = null!;
    private IChannelRepository _channels = null!;
    private IMessageRepository _messages = null!;
    private ICurrentUser _currentUser = null!;
    private AccessService _access = null!;

    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _ownerId = Guid.NewGuid();
    private readonly Guid _serverId = Guid.NewGuid();
    private readonly Guid _channelId = Guid.NewGuid();
    private readonly DateTimeOffset _now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [SetUp]
    public void SetUp()
    {
        _servers = A.Fake<IServerRepository>();
        _channels = A.Fake<IChannelRepository>();
        _messages = A.Fake<IMessageRepository>();
        _currentUser = A.Fake<ICurrentUser>();

        A.CallTo(() => _currentUser.UserId).Returns(_userId);

        _access = new AccessService(_servers, _channels, _messages, _currentUser);
    }

    [Test]
    public async Task EnsureMemberAsync_WhenUserIsMember_ReturnsOk()
    {
        var server = Server.Create(_serverId, _ownerId, "Server", Guid.NewGuid(), _now).Server;
        var member = ServerMember.Create(_serverId, _userId, _now);
        A.CallTo(() => _servers.GetWithMembershipAsync(_serverId, _userId, A<CancellationToken>._))
            .Returns(new ServerMembership(server, member));

        var result = await _access.EnsureMemberAsync(_serverId, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public async Task EnsureMemberAsync_WhenServerNotFound_ReturnsResourceNotFound()
    {
        A.CallTo(() => _servers.GetWithMembershipAsync(_serverId, _userId, A<CancellationToken>._))
            .Returns((ServerMembership?)null);

        var result = await _access.EnsureMemberAsync(_serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.ResourceNotFound));
    }

    [Test]
    public async Task EnsureMemberAsync_WhenServerExistsButNotMember_ReturnsMembershipRequired()
    {
        var server = Server.Create(_serverId, _ownerId, "Server", Guid.NewGuid(), _now).Server;
        A.CallTo(() => _servers.GetWithMembershipAsync(_serverId, _userId, A<CancellationToken>._))
            .Returns(new ServerMembership(server, null));

        var result = await _access.EnsureMemberAsync(_serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MembershipRequired));
    }

    [Test]
    public async Task GetServerForMemberAsync_WhenMember_ReturnsServer()
    {
        var server = Server.Create(_serverId, _ownerId, "Server", Guid.NewGuid(), _now).Server;
        var member = ServerMember.Create(_serverId, _userId, _now);
        A.CallTo(() => _servers.GetWithMembershipAsync(_serverId, _userId, A<CancellationToken>._))
            .Returns(new ServerMembership(server, member));

        var result = await _access.GetServerForMemberAsync(_serverId, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value, Is.SameAs(server));
    }

    [Test]
    public async Task EnsureOwnerAsync_WhenServerNotFound_ReturnsResourceNotFound()
    {
        A.CallTo(() => _servers.GetByIdAsync(_serverId, A<CancellationToken>._)).Returns((Server?)null);

        var result = await _access.EnsureOwnerAsync(_serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.ResourceNotFound));
    }

    [Test]
    public async Task EnsureOwnerAsync_WhenCallerIsNotOwner_ReturnsOwnerRequired()
    {
        var server = Server.Create(_serverId, _ownerId, "Server", Guid.NewGuid(), _now).Server;
        A.CallTo(() => _servers.GetByIdAsync(_serverId, A<CancellationToken>._)).Returns(server);

        var result = await _access.EnsureOwnerAsync(_serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.OwnerRequired));
    }

    [Test]
    public async Task EnsureOwnerAsync_WhenCallerIsOwner_ReturnsOk()
    {
        var server = Server.Create(_serverId, _userId, "Server", Guid.NewGuid(), _now).Server;
        A.CallTo(() => _servers.GetByIdAsync(_serverId, A<CancellationToken>._)).Returns(server);

        var result = await _access.EnsureOwnerAsync(_serverId, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public async Task EnsureCanCreateChannelAsync_WhenServerNotFound_ReturnsResourceNotFound()
    {
        A.CallTo(() => _servers.GetByIdAsync(_serverId, A<CancellationToken>._)).Returns((Server?)null);

        var result = await _access.EnsureCanCreateChannelAsync(_serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.ResourceNotFound));
    }

    [Test]
    public async Task EnsureCanCreateChannelAsync_WhenCallerIsNotOwner_ReturnsOwnerRequired()
    {
        var server = Server.Create(_serverId, _ownerId, "Server", Guid.NewGuid(), _now).Server;
        A.CallTo(() => _servers.GetByIdAsync(_serverId, A<CancellationToken>._)).Returns(server);

        var result = await _access.EnsureCanCreateChannelAsync(_serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.OwnerRequired));
    }

    [Test]
    public async Task EnsureCanCreateInviteAsync_WhenCallerIsOwner_ReturnsOk()
    {
        var server = Server.Create(_serverId, _userId, "Server", Guid.NewGuid(), _now).Server;
        A.CallTo(() => _servers.GetByIdAsync(_serverId, A<CancellationToken>._)).Returns(server);

        var result = await _access.EnsureCanCreateInviteAsync(_serverId, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public async Task GetMembershipForLeaveAsync_WhenServerNotFound_ReturnsResourceNotFound()
    {
        A.CallTo(() => _servers.GetWithMembershipAsync(_serverId, _userId, A<CancellationToken>._))
            .Returns((ServerMembership?)null);

        var result = await _access.GetMembershipForLeaveAsync(_serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.ResourceNotFound));
    }

    [Test]
    public async Task GetMembershipForLeaveAsync_WhenNotMember_ReturnsMembershipRequired()
    {
        var server = Server.Create(_serverId, _ownerId, "Server", Guid.NewGuid(), _now).Server;
        A.CallTo(() => _servers.GetWithMembershipAsync(_serverId, _userId, A<CancellationToken>._))
            .Returns(new ServerMembership(server, null));

        var result = await _access.GetMembershipForLeaveAsync(_serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MembershipRequired));
    }

    [Test]
    public async Task GetMembershipForLeaveAsync_WhenCallerIsMember_ReturnsServerAndMembership()
    {
        var server = Server.Create(_serverId, _ownerId, "Server", Guid.NewGuid(), _now).Server;
        var member = ServerMember.Create(_serverId, _userId, _now);
        A.CallTo(() => _servers.GetWithMembershipAsync(_serverId, _userId, A<CancellationToken>._))
            .Returns(new ServerMembership(server, member));

        var result = await _access.GetMembershipForLeaveAsync(_serverId, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Server, Is.SameAs(server));
        Assert.That(result.Value.Member, Is.SameAs(member));
    }

    [Test]
    public async Task EnsureCanPostMessageAsync_WhenChannelNotFound_ReturnsResourceNotFound()
    {
        A.CallTo(() => _channels.GetAccessAsync(_serverId, _channelId, _userId, A<CancellationToken>._))
            .Returns((ChannelAccess?)null);

        var result = await _access.EnsureCanPostMessageAsync(_serverId, _channelId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.ResourceNotFound));
    }

    [Test]
    public async Task EnsureCanPostMessageAsync_WhenNotMember_ReturnsMembershipRequired()
    {
        A.CallTo(() => _channels.GetAccessAsync(_serverId, _channelId, _userId, A<CancellationToken>._))
            .Returns(new ChannelAccess(IsMember: false));

        var result = await _access.EnsureCanPostMessageAsync(_serverId, _channelId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MembershipRequired));
    }

    [Test]
    public async Task EnsureCanPostMessageAsync_WhenMember_ReturnsOk()
    {
        A.CallTo(() => _channels.GetAccessAsync(_serverId, _channelId, _userId, A<CancellationToken>._))
            .Returns(new ChannelAccess(IsMember: true));

        var result = await _access.EnsureCanPostMessageAsync(_serverId, _channelId, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public async Task GetMessageForModificationAsync_WhenChannelNotFound_ReturnsResourceNotFound()
    {
        A.CallTo(() => _messages.GetForModificationAsync(
                _serverId, _channelId, A<Guid>._, _userId, A<CancellationToken>._))
            .Returns((MessageAccess?)null);

        var result = await _access.GetMessageForModificationAsync(
            _serverId, _channelId, Guid.NewGuid(), CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.ResourceNotFound));
    }

    [Test]
    public async Task GetMessageForModificationAsync_WhenNotMember_ReturnsMembershipRequired()
    {
        var message = Message.Create(Guid.NewGuid(), _serverId, _channelId, _userId, "Hello", _now);
        A.CallTo(() => _messages.GetForModificationAsync(
                _serverId, _channelId, message.Id, _userId, A<CancellationToken>._))
            .Returns(new MessageAccess(message, null));

        var result = await _access.GetMessageForModificationAsync(
            _serverId, _channelId, message.Id, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MembershipRequired));
    }

    [Test]
    public async Task GetMessageForModificationAsync_WhenNotMemberAndMessageMissing_DoesNotLeakExistence()
    {
        var messageId = Guid.NewGuid();
        A.CallTo(() => _messages.GetForModificationAsync(
                _serverId, _channelId, messageId, _userId, A<CancellationToken>._))
            .Returns(new MessageAccess(null, null));

        var result = await _access.GetMessageForModificationAsync(
            _serverId, _channelId, messageId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MembershipRequired));
    }

    [Test]
    public async Task GetMessageForModificationAsync_WhenNotAuthor_ReturnsMessageNotAuthor()
    {
        var message = Message.Create(Guid.NewGuid(), _serverId, _channelId, _ownerId, "Hello", _now);
        var member = ServerMember.Create(_serverId, _userId, _now);
        A.CallTo(() => _messages.GetForModificationAsync(
                _serverId, _channelId, message.Id, _userId, A<CancellationToken>._))
            .Returns(new MessageAccess(message, member));

        var result = await _access.GetMessageForModificationAsync(
            _serverId, _channelId, message.Id, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MessageNotAuthor));
    }

    [Test]
    public async Task GetMessageForModificationAsync_WhenAuthorAndMember_ReturnsMessage()
    {
        var message = Message.Create(Guid.NewGuid(), _serverId, _channelId, _userId, "Hello", _now);
        var member = ServerMember.Create(_serverId, _userId, _now);
        A.CallTo(() => _messages.GetForModificationAsync(
                _serverId, _channelId, message.Id, _userId, A<CancellationToken>._))
            .Returns(new MessageAccess(message, member));

        var result = await _access.GetMessageForModificationAsync(
            _serverId, _channelId, message.Id, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value, Is.SameAs(message));
    }
}
