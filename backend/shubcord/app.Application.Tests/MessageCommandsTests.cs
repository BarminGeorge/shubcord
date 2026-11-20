using app.Application.Abstractions;
using app.Application.Abstractions.Repositories.Write;
using app.Application.Commands;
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
public class MessageCommandsTests
{
    private IServerRepository _servers = null!;
    private IChannelRepository _channels = null!;
    private IMessageRepository _messages = null!;
    private IAccessService _access = null!;
    private ICurrentUser _currentUser = null!;
    private TimeProvider _timeProvider = null!;
    private IUnitOfWork _unitOfWork = null!;
    private MessageCommands _commands = null!;

    private readonly Guid _userId = Guid.NewGuid();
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
        _timeProvider = A.Fake<TimeProvider>();
        _unitOfWork = A.Fake<IUnitOfWork>();

        A.CallTo(() => _currentUser.UserId).Returns(_userId);
        A.CallTo(() => _timeProvider.GetUtcNow()).Returns(_now);

        _access = new AccessService(_servers, _channels, _messages, _currentUser);
        _commands = new MessageCommands(
            _messages,
            _access,
            _currentUser,
            _timeProvider,
            _unitOfWork);
    }

    [Test]
    public async Task SendAsync_WhenChannelNotFound_ReturnsResourceNotFound()
    {
        A.CallTo(() => _channels.GetAccessAsync(_serverId, _channelId, _userId, A<CancellationToken>._))
            .Returns((ChannelAccess?)null);

        var result = await _commands.SendAsync(_serverId, _channelId, "Hello", CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.ResourceNotFound));
        A.CallTo(() => _messages.Add(A<Message>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task SendAsync_WhenUserIsNotMember_ReturnsMembershipRequired()
    {
        A.CallTo(() => _channels.GetAccessAsync(_serverId, _channelId, _userId, A<CancellationToken>._))
            .Returns(new ChannelAccess(IsMember: false));

        var result = await _commands.SendAsync(_serverId, _channelId, "Hello", CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MembershipRequired));
        A.CallTo(() => _messages.Add(A<Message>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task SendAsync_WhenBodyIsEmpty_ReturnsValidationError()
    {
        A.CallTo(() => _channels.GetAccessAsync(_serverId, _channelId, _userId, A<CancellationToken>._))
            .Returns(new ChannelAccess(IsMember: true));

        var result = await _commands.SendAsync(_serverId, _channelId, "   ", CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MessageBodyInvalid));
        A.CallTo(() => _messages.Add(A<Message>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task SendAsync_WhenMember_CreatesAndSaves()
    {
        A.CallTo(() => _channels.GetAccessAsync(_serverId, _channelId, _userId, A<CancellationToken>._))
            .Returns(new ChannelAccess(IsMember: true));

        var result = await _commands.SendAsync(_serverId, _channelId, " Hello ", CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Body, Is.EqualTo("Hello"));
        Assert.That(result.Value.AuthorId, Is.EqualTo(_userId));
        A.CallTo(() => _messages.Add(A<Message>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => _unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task EditAsync_WhenMessageNotFound_ReturnsResourceNotFound()
    {
        A.CallTo(() => _messages.GetForModificationAsync(
                _serverId, _channelId, A<Guid>._, _userId, A<CancellationToken>._))
            .Returns((MessageAccess?)null);

        var result = await _commands.EditAsync(
            _serverId,
            _channelId,
            Guid.NewGuid(),
            1,
            "Edited",
            CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.ResourceNotFound));
    }

    [Test]
    public async Task EditAsync_WhenCallerIsAuthorAndMember_UpdatesAndSaves()
    {
        var message = Message.Create(
            Guid.NewGuid(),
            _serverId,
            _channelId,
            _userId,
            "Hello",
            _now);
        var member = ServerMember.Create(_serverId, _userId, _now);

        A.CallTo(() => _messages.GetForModificationAsync(
                _serverId, _channelId, message.Id, _userId, A<CancellationToken>._))
            .Returns(new MessageAccess(message, member));
        A.CallTo(() => _unitOfWork.SaveChangesAsync(
                A<CancellationToken>._, DomainErrors.MessageVersionConflict))
            .Returns(Result.Ok());

        var result = await _commands.EditAsync(
            _serverId,
            _channelId,
            message.Id,
            1,
            "Edited",
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Body, Is.EqualTo("Edited"));
        A.CallTo(() => _messages.Update(message, 1)).MustHaveHappenedOnceExactly();
        A.CallTo(() => _unitOfWork.SaveChangesAsync(
                A<CancellationToken>._, DomainErrors.MessageVersionConflict))
            .MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task EditAsync_WhenConcurrentUpdateWins_ReturnsVersionConflict()
    {
        var message = Message.Create(Guid.NewGuid(), _serverId, _channelId, _userId, "Hello", _now);
        var member = ServerMember.Create(_serverId, _userId, _now);

        A.CallTo(() => _messages.GetForModificationAsync(
                _serverId, _channelId, message.Id, _userId, A<CancellationToken>._))
            .Returns(new MessageAccess(message, member));
        A.CallTo(() => _unitOfWork.SaveChangesAsync(
                A<CancellationToken>._, DomainErrors.MessageVersionConflict))
            .Returns(Result.Fail(DomainErrors.MessageVersionConflict));

        var result = await _commands.EditAsync(
            _serverId,
            _channelId,
            message.Id,
            1,
            "Edited",
            CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MessageVersionConflict));
    }

    [Test]
    public async Task DeleteAsync_WhenAuthorAndMember_DeletesAndSaves()
    {
        var message = Message.Create(Guid.NewGuid(), _serverId, _channelId, _userId, "Hello", _now);
        var member = ServerMember.Create(_serverId, _userId, _now);

        A.CallTo(() => _messages.GetForModificationAsync(
                _serverId, _channelId, message.Id, _userId, A<CancellationToken>._))
            .Returns(new MessageAccess(message, member));
        A.CallTo(() => _unitOfWork.SaveChangesAsync(
                A<CancellationToken>._, DomainErrors.MessageVersionConflict))
            .Returns(Result.Ok());

        var result = await _commands.DeleteAsync(
            _serverId,
            _channelId,
            message.Id,
            1,
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(message.IsDeleted, Is.True);
        A.CallTo(() => _messages.Update(message, 1)).MustHaveHappenedOnceExactly();
        A.CallTo(() => _unitOfWork.SaveChangesAsync(
                A<CancellationToken>._, DomainErrors.MessageVersionConflict))
            .MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task DeleteAsync_WhenConcurrentUpdateWins_ReturnsVersionConflict()
    {
        var message = Message.Create(Guid.NewGuid(), _serverId, _channelId, _userId, "Hello", _now);
        var member = ServerMember.Create(_serverId, _userId, _now);

        A.CallTo(() => _messages.GetForModificationAsync(
                _serverId, _channelId, message.Id, _userId, A<CancellationToken>._))
            .Returns(new MessageAccess(message, member));
        A.CallTo(() => _unitOfWork.SaveChangesAsync(
                A<CancellationToken>._, DomainErrors.MessageVersionConflict))
            .Returns(Result.Fail(DomainErrors.MessageVersionConflict));

        var result = await _commands.DeleteAsync(
            _serverId,
            _channelId,
            message.Id,
            1,
            CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MessageVersionConflict));
    }
}
