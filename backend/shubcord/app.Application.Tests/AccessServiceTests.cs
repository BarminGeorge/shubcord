using app.Application.Abstractions;
using app.Application.Abstractions.Repositories.Write;
using app.Application.Errors;
using app.Application.Models;
using app.Application.Services;
using app.Domain.Errors;
using app.Domain.Messages;
using app.Domain.Servers;
using FakeItEasy;
using FluentResults;
using NUnit.Framework;

namespace app.Application.Tests;

[TestFixture]
public class AccessServiceTests
{
    private IServerRepository servers = null!;
    private IChannelRepository channels = null!;
    private IMessageRepository messages = null!;
    private ICurrentUserProfile currentUser = null!;
    private AccessService access = null!;

    private readonly Guid userId = Guid.NewGuid();
    private readonly Guid ownerId = Guid.NewGuid();
    private readonly Guid serverId = Guid.NewGuid();
    private readonly Guid channelId = Guid.NewGuid();
    private readonly DateTimeOffset now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [SetUp]
    public void SetUp()
    {
        servers = A.Fake<IServerRepository>();
        channels = A.Fake<IChannelRepository>();
        messages = A.Fake<IMessageRepository>();
        currentUser = new StubCurrentUserProfile(userId);

        access = new AccessService(servers, channels, messages, currentUser);
    }

    [Test]
    public async Task EnsureMemberAsync_WhenCurrentUserFails_ReturnsUserError()
    {
        var failingAccess = CreateWithFailingUser(ApplicationErrors.UserProfileCreationConflict);

        var result = await failingAccess.EnsureMemberAsync(serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.UserProfileCreationConflict));
    }

    [Test]
    public async Task EnsureMemberAsync_WhenUserIsMember_ReturnsOk()
    {
        var server = Server.Create(serverId, ownerId, "Server", now);
        var member = ServerMember.Create(serverId, userId, now);
        A.CallTo(() => servers.GetWithMembershipAsync(serverId, userId, A<CancellationToken>._))
            .Returns(new ServerMembership(server, member));

        var result = await access.EnsureMemberAsync(serverId, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public async Task EnsureMemberAsync_WhenServerNotFound_ReturnsResourceNotFound()
    {
        A.CallTo(() => servers.GetWithMembershipAsync(serverId, userId, A<CancellationToken>._))
            .Returns((ServerMembership?)null);

        var result = await access.EnsureMemberAsync(serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.ResourceNotFound));
    }

    [Test]
    public async Task EnsureMemberAsync_WhenServerExistsButNotMember_ReturnsMembershipRequired()
    {
        var server = Server.Create(serverId, ownerId, "Server", now);
        A.CallTo(() => servers.GetWithMembershipAsync(serverId, userId, A<CancellationToken>._))
            .Returns(new ServerMembership(server, null));

        var result = await access.EnsureMemberAsync(serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MembershipRequired));
    }

    [Test]
    public async Task EnsureOwnerAsync_WhenCurrentUserFails_ReturnsUserError()
    {
        var failingAccess = CreateWithFailingUser(ApplicationErrors.UserProfileCreationConflict);

        var result = await failingAccess.EnsureOwnerAsync(serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.UserProfileCreationConflict));
    }

    [Test]
    public async Task EnsureOwnerAsync_WhenServerNotFound_ReturnsResourceNotFound()
    {
        A.CallTo(() => servers.GetByIdAsync(serverId, A<CancellationToken>._)).Returns((Server?)null);

        var result = await access.EnsureOwnerAsync(serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.ResourceNotFound));
    }

    [Test]
    public async Task EnsureOwnerAsync_WhenCallerIsNotOwner_ReturnsOwnerRequired()
    {
        var server = Server.Create(serverId, ownerId, "Server", now);
        A.CallTo(() => servers.GetByIdAsync(serverId, A<CancellationToken>._)).Returns(server);

        var result = await access.EnsureOwnerAsync(serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.OwnerRequired));
    }

    [Test]
    public async Task EnsureOwnerAsync_WhenCallerIsOwner_ReturnsOk()
    {
        var server = Server.Create(serverId, userId, "Server", now);
        A.CallTo(() => servers.GetByIdAsync(serverId, A<CancellationToken>._)).Returns(server);

        var result = await access.EnsureOwnerAsync(serverId, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public async Task GetMembershipForLeaveAsync_WhenCurrentUserFails_ReturnsUserError()
    {
        var failingAccess = CreateWithFailingUser(ApplicationErrors.UserProfileCreationConflict);

        var result = await failingAccess.GetMembershipForLeaveAsync(serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.UserProfileCreationConflict));
    }

    [Test]
    public async Task GetMembershipForLeaveAsync_WhenServerNotFound_ReturnsResourceNotFound()
    {
        A.CallTo(() => servers.GetWithMembershipAsync(serverId, userId, A<CancellationToken>._))
            .Returns((ServerMembership?)null);

        var result = await access.GetMembershipForLeaveAsync(serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.ResourceNotFound));
    }

    [Test]
    public async Task GetMembershipForLeaveAsync_WhenNotMember_ReturnsMembershipRequired()
    {
        var server = Server.Create(serverId, ownerId, "Server", now);
        A.CallTo(() => servers.GetWithMembershipAsync(serverId, userId, A<CancellationToken>._))
            .Returns(new ServerMembership(server, null));

        var result = await access.GetMembershipForLeaveAsync(serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MembershipRequired));
    }

    [Test]
    public async Task GetMembershipForLeaveAsync_WhenCallerIsMember_ReturnsServerAndMembership()
    {
        var server = Server.Create(serverId, ownerId, "Server", now);
        var member = ServerMember.Create(serverId, userId, now);
        A.CallTo(() => servers.GetWithMembershipAsync(serverId, userId, A<CancellationToken>._))
            .Returns(new ServerMembership(server, member));

        var result = await access.GetMembershipForLeaveAsync(serverId, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Server, Is.SameAs(server));
        Assert.That(result.Value.Member, Is.SameAs(member));
    }

    [Test]
    public async Task EnsureChannelMemberAsync_WhenCurrentUserFails_ReturnsUserError()
    {
        var failingAccess = CreateWithFailingUser(ApplicationErrors.UserProfileCreationConflict);

        var result = await failingAccess.EnsureChannelMemberAsync(serverId, channelId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.UserProfileCreationConflict));
    }

    [Test]
    public async Task EnsureChannelMemberAsync_WhenChannelNotFound_ReturnsResourceNotFound()
    {
        A.CallTo(() => channels.GetAccessAsync(serverId, channelId, userId, A<CancellationToken>._))
            .Returns((ChannelAccess?)null);

        var result = await access.EnsureChannelMemberAsync(serverId, channelId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.ResourceNotFound));
    }

    [Test]
    public async Task EnsureChannelMemberAsync_WhenNotMember_ReturnsMembershipRequired()
    {
        A.CallTo(() => channels.GetAccessAsync(serverId, channelId, userId, A<CancellationToken>._))
            .Returns(new ChannelAccess(IsMember: false));

        var result = await access.EnsureChannelMemberAsync(serverId, channelId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MembershipRequired));
    }

    [Test]
    public async Task EnsureChannelMemberAsync_WhenMember_ReturnsOk()
    {
        A.CallTo(() => channels.GetAccessAsync(serverId, channelId, userId, A<CancellationToken>._))
            .Returns(new ChannelAccess(IsMember: true));

        var result = await access.EnsureChannelMemberAsync(serverId, channelId, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public async Task GetMessageForModificationAsync_WhenCurrentUserFails_ReturnsUserError()
    {
        var failingAccess = CreateWithFailingUser(ApplicationErrors.UserProfileCreationConflict);

        var result = await failingAccess.GetMessageForModificationAsync(
            serverId, channelId, Guid.NewGuid(), CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.UserProfileCreationConflict));
    }

    [Test]
    public async Task GetMessageForModificationAsync_WhenChannelNotFound_ReturnsResourceNotFound()
    {
        A.CallTo(() => messages.GetForModificationAsync(
                serverId, channelId, A<Guid>._, userId, A<CancellationToken>._))
            .Returns((MessageAccess?)null);

        var result = await access.GetMessageForModificationAsync(
            serverId, channelId, Guid.NewGuid(), CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.ResourceNotFound));
    }

    [Test]
    public async Task GetMessageForModificationAsync_WhenNotMember_ReturnsMembershipRequired()
    {
        var message = Message.Create(Guid.NewGuid(), serverId, channelId, userId, "Hello", now);
        A.CallTo(() => messages.GetForModificationAsync(
                serverId, channelId, message.Id, userId, A<CancellationToken>._))
            .Returns(new MessageAccess(message, null));

        var result = await access.GetMessageForModificationAsync(
            serverId, channelId, message.Id, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MembershipRequired));
    }

    [Test]
    public async Task GetMessageForModificationAsync_WhenNotMemberAndMessageMissing_DoesNotLeakExistence()
    {
        var messageId = Guid.NewGuid();
        A.CallTo(() => messages.GetForModificationAsync(
                serverId, channelId, messageId, userId, A<CancellationToken>._))
            .Returns(new MessageAccess(null, null));

        var result = await access.GetMessageForModificationAsync(
            serverId, channelId, messageId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MembershipRequired));
    }

    [Test]
    public async Task GetMessageForModificationAsync_WhenMemberAndMessageMissing_ReturnsResourceNotFound()
    {
        var messageId = Guid.NewGuid();
        var member = ServerMember.Create(serverId, userId, now);
        A.CallTo(() => messages.GetForModificationAsync(
                serverId, channelId, messageId, userId, A<CancellationToken>._))
            .Returns(new MessageAccess(null, member));

        var result = await access.GetMessageForModificationAsync(
            serverId, channelId, messageId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.ResourceNotFound));
    }

    [Test]
    public async Task GetMessageForModificationAsync_WhenNotAuthor_ReturnsMessageNotAuthor()
    {
        var message = Message.Create(Guid.NewGuid(), serverId, channelId, ownerId, "Hello", now);
        var member = ServerMember.Create(serverId, userId, now);
        A.CallTo(() => messages.GetForModificationAsync(
                serverId, channelId, message.Id, userId, A<CancellationToken>._))
            .Returns(new MessageAccess(message, member));

        var result = await access.GetMessageForModificationAsync(
            serverId, channelId, message.Id, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MessageNotAuthor));
    }

    [Test]
    public async Task GetMessageForModificationAsync_WhenAuthorAndMember_ReturnsMessage()
    {
        var message = Message.Create(Guid.NewGuid(), serverId, channelId, userId, "Hello", now);
        var member = ServerMember.Create(serverId, userId, now);
        A.CallTo(() => messages.GetForModificationAsync(
                serverId, channelId, message.Id, userId, A<CancellationToken>._))
            .Returns(new MessageAccess(message, member));

        var result = await access.GetMessageForModificationAsync(
            serverId, channelId, message.Id, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value, Is.SameAs(message));
    }

    private AccessService CreateWithFailingUser(IError error) =>
        new(servers, channels, messages, StubCurrentUserProfile.Failed(error));
}
