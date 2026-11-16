using app.Application.Abstractions;
using app.Application.Abstractions.Repositories;
using app.Application.Abstractions.Services;
using app.Application.Services;
using app.Domain.Channels;
using app.Domain.Errors;
using app.Domain.Messages;
using app.Domain.Servers;
using FakeItEasy;
using NUnit.Framework;

namespace app.Application.Tests;

[TestFixture]
public class MessageServiceTests
{
    private IServerRepository _servers = null!;
    private IServerMemberRepository _members = null!;
    private IChannelRepository _channels = null!;
    private IMessageRepository _messages = null!;
    private IAccessService _access = null!;
    private ICurrentUser _currentUser = null!;
    private TimeProvider _timeProvider = null!;
    private IUnitOfWork _unitOfWork = null!;
    private MessageService _service = null!;

    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _serverId = Guid.NewGuid();
    private readonly Guid _channelId = Guid.NewGuid();
    private readonly DateTimeOffset _now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [SetUp]
    public void SetUp()
    {
        _servers = A.Fake<IServerRepository>();
        _members = A.Fake<IServerMemberRepository>();
        _channels = A.Fake<IChannelRepository>();
        _messages = A.Fake<IMessageRepository>();
        _currentUser = A.Fake<ICurrentUser>();
        _timeProvider = A.Fake<TimeProvider>();
        _unitOfWork = A.Fake<IUnitOfWork>();

        A.CallTo(() => _currentUser.UserId).Returns(_userId);
        A.CallTo(() => _timeProvider.GetUtcNow()).Returns(_now);

        _access = new AccessService(_members, _currentUser);
        _service = new MessageService(
            _servers,
            _members,
            _channels,
            _messages,
            _access,
            _currentUser,
            _timeProvider,
            _unitOfWork);
    }

    [Test]
    public async Task SendAsync_WhenUserIsNotMember_ReturnsMembershipRequired()
    {
        var server = Server.Create(_serverId, Guid.NewGuid(), "Test Server", Guid.NewGuid(), _now).Server;
        A.CallTo(() => _servers.GetByIdAsync(_serverId, A<CancellationToken>._)).Returns(server);
        A.CallTo(() => _members.IsMemberAsync(_serverId, _userId, A<CancellationToken>._)).Returns(false);

        var result = await _service.SendAsync(_serverId, _channelId, "Hello", CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MembershipRequired));
        A.CallTo(() => _messages.Add(A<Message>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task SendAsync_WhenUserIsMember_CreatesAndSavesMessage()
    {
        var server = Server.Create(_serverId, _userId, "Test Server", Guid.NewGuid(), _now).Server;
        var channel = Channel.Create(_channelId, _serverId, "general", _userId, _now);
        A.CallTo(() => _servers.GetByIdAsync(_serverId, A<CancellationToken>._)).Returns(server);
        A.CallTo(() => _members.IsMemberAsync(_serverId, _userId, A<CancellationToken>._)).Returns(true);
        A.CallTo(() => _channels.GetByIdAsync(_serverId, _channelId, A<CancellationToken>._)).Returns(channel);

        var result = await _service.SendAsync(_serverId, _channelId, "Hello world", CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Body, Is.EqualTo("Hello world"));
        Assert.That(result.Value.Revision, Is.EqualTo(1));
        A.CallTo(() => _messages.Add(A<Message>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => _unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task EditAsync_WhenMemoryRevisionMismatch_ReturnsVersionConflict()
    {
        var message = Message.Create(Guid.NewGuid(), _serverId, _channelId, _userId, "Original", _now);
        var membership = ServerMember.Create(_serverId, _userId, _now);

        A.CallTo(() => _messages.GetByIdAsync(_serverId, _channelId, message.Id, A<CancellationToken>._)).Returns(message);
        A.CallTo(() => _members.GetAsync(_serverId, _userId, A<CancellationToken>._)).Returns(membership);

        var result = await _service.EditAsync(_serverId, _channelId, message.Id, expectedRevision: 999, "Edited", CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MessageVersionConflict));
        A.CallTo(() => _messages.UpdateAsync(A<Message>._, A<int>._, A<CancellationToken>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task EditAsync_WhenConcurrentUpdateConflictOnSave_ReturnsVersionConflict()
    {
        var message = Message.Create(Guid.NewGuid(), _serverId, _channelId, _userId, "Original", _now);
        var membership = ServerMember.Create(_serverId, _userId, _now);

        A.CallTo(() => _messages.GetByIdAsync(_serverId, _channelId, message.Id, A<CancellationToken>._)).Returns(message);
        A.CallTo(() => _members.GetAsync(_serverId, _userId, A<CancellationToken>._)).Returns(membership);
        A.CallTo(() => _messages.UpdateAsync(message, 1, A<CancellationToken>._)).Returns(false);

        var result = await _service.EditAsync(_serverId, _channelId, message.Id, expectedRevision: 1, "Edited", CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MessageVersionConflict));
        A.CallTo(() => _unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task EditAsync_WhenSuccessful_IncrementsRevisionAndSaves()
    {
        var message = Message.Create(Guid.NewGuid(), _serverId, _channelId, _userId, "Original", _now);
        var membership = ServerMember.Create(_serverId, _userId, _now);

        A.CallTo(() => _messages.GetByIdAsync(_serverId, _channelId, message.Id, A<CancellationToken>._)).Returns(message);
        A.CallTo(() => _members.GetAsync(_serverId, _userId, A<CancellationToken>._)).Returns(membership);
        A.CallTo(() => _messages.UpdateAsync(message, 1, A<CancellationToken>._)).Returns(true);

        var result = await _service.EditAsync(_serverId, _channelId, message.Id, expectedRevision: 1, "Edited", CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Body, Is.EqualTo("Edited"));
        Assert.That(result.Value.Revision, Is.EqualTo(2));
        A.CallTo(() => _messages.UpdateAsync(message, 1, A<CancellationToken>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => _unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task DeleteAsync_WhenConcurrentUpdateConflictOnSave_ReturnsVersionConflict()
    {
        var message = Message.Create(Guid.NewGuid(), _serverId, _channelId, _userId, "Original", _now);
        var membership = ServerMember.Create(_serverId, _userId, _now);

        A.CallTo(() => _messages.GetByIdAsync(_serverId, _channelId, message.Id, A<CancellationToken>._)).Returns(message);
        A.CallTo(() => _members.GetAsync(_serverId, _userId, A<CancellationToken>._)).Returns(membership);
        A.CallTo(() => _messages.UpdateAsync(message, 1, A<CancellationToken>._)).Returns(false);

        var result = await _service.DeleteAsync(_serverId, _channelId, message.Id, expectedRevision: 1, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MessageVersionConflict));
        A.CallTo(() => _unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task DeleteAsync_WhenAlreadyDeleted_IsIdempotentAndDoesNotUpdate()
    {
        var message = Message.Create(Guid.NewGuid(), _serverId, _channelId, _userId, "Original", _now);
        var membership = ServerMember.Create(_serverId, _userId, _now);
        message.Delete(1, _now);

        A.CallTo(() => _messages.GetByIdAsync(_serverId, _channelId, message.Id, A<CancellationToken>._)).Returns(message);
        A.CallTo(() => _members.GetAsync(_serverId, _userId, A<CancellationToken>._)).Returns(membership);

        var result = await _service.DeleteAsync(_serverId, _channelId, message.Id, expectedRevision: 2, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        A.CallTo(() => _messages.UpdateAsync(A<Message>._, A<int>._, A<CancellationToken>._)).MustNotHaveHappened();
        A.CallTo(() => _unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task GetHistoryAsync_PassesCursorAndLimitToRepository()
    {
        var server = Server.Create(_serverId, _userId, "Test Server", Guid.NewGuid(), _now).Server;
        var channel = Channel.Create(_channelId, _serverId, "general", _userId, _now);
        var cursorId = Guid.NewGuid();
        var cursorTime = _now.AddMinutes(-5);
        var cursor = (cursorTime, cursorId);

        A.CallTo(() => _servers.GetByIdAsync(_serverId, A<CancellationToken>._)).Returns(server);
        A.CallTo(() => _members.IsMemberAsync(_serverId, _userId, A<CancellationToken>._)).Returns(true);
        A.CallTo(() => _channels.GetByIdAsync(_serverId, _channelId, A<CancellationToken>._)).Returns(channel);
        A.CallTo(() => _messages.GetHistoryAsync(_serverId, _channelId, cursor, 50, A<CancellationToken>._))
            .Returns(Array.Empty<Message>());

        var result = await _service.GetHistoryAsync(_serverId, _channelId, cursor, 50, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        A.CallTo(() => _messages.GetHistoryAsync(_serverId, _channelId, cursor, 50, A<CancellationToken>._))
            .MustHaveHappenedOnceExactly();
    }
}
