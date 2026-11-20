using app.Application.Abstractions;
using app.Application.Abstractions.Repositories.Read;
using app.Application.Abstractions.Repositories.Write;
using app.Application.Models;
using app.Application.Queries;
using app.Application.Services;
using app.Domain.Errors;
using FakeItEasy;
using NUnit.Framework;

namespace app.Application.Tests;

[TestFixture]
public class MessageQueriesTests
{
    private IServerRepository _servers = null!;
    private IChannelRepository _channels = null!;
    private IMessageRepository _messageRepository = null!;
    private IChannelMessageReadRepository _messageReads = null!;
    private IAccessService _access = null!;
    private ICurrentUser _currentUser = null!;
    private MessageQueries _queries = null!;

    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _serverId = Guid.NewGuid();
    private readonly Guid _channelId = Guid.NewGuid();
    private readonly DateTimeOffset _now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [SetUp]
    public void SetUp()
    {
        _servers = A.Fake<IServerRepository>();
        _channels = A.Fake<IChannelRepository>();
        _messageRepository = A.Fake<IMessageRepository>();
        _messageReads = A.Fake<IChannelMessageReadRepository>();
        _currentUser = A.Fake<ICurrentUser>();

        A.CallTo(() => _currentUser.UserId).Returns(_userId);

        _access = new AccessService(_servers, _channels, _messageRepository, _currentUser);
        _queries = new MessageQueries(_messageReads, _access);
    }

    [Test]
    public async Task GetHistoryAsync_DecodesCursorAndPassesLimitPlusOne()
    {
        var cursorId = Guid.NewGuid();
        var cursorTime = _now.AddMinutes(-5);
        var cursor = CursorToken.Encode(cursorTime, cursorId);

        A.CallTo(() => _channels.GetAccessAsync(_serverId, _channelId, _userId, A<CancellationToken>._))
            .Returns(new ChannelAccess(IsMember: true));
        A.CallTo(() => _messageReads.GetHistoryAsync(
                _serverId,
                _channelId,
                A<(DateTimeOffset, Guid)?>.That.Matches(
                    value => value.HasValue
                        && value.Value.Item1 == cursorTime
                        && value.Value.Item2 == cursorId),
                51,
                A<CancellationToken>._))
            .Returns(Array.Empty<ChannelMessageRecord>());

        var result = await _queries.GetHistoryAsync(
            _serverId,
            _channelId,
            cursor,
            50,
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Items, Is.Empty);
        Assert.That(result.Value.HasMore, Is.False);
        Assert.That(result.Value.NextCursor, Is.Null);
    }

    [Test]
    public async Task GetHistoryAsync_WhenMoreRecordsExist_ReturnsNextCursor()
    {
        var records = Enumerable.Range(0, 51)
            .Select(index => new ChannelMessageRecord(
                Guid.NewGuid(),
                _channelId,
                _serverId,
                _userId,
                "User",
                "Hello",
                _now.AddMinutes(-index),
                null,
                null,
                1))
            .ToArray();

        A.CallTo(() => _channels.GetAccessAsync(_serverId, _channelId, _userId, A<CancellationToken>._))
            .Returns(new ChannelAccess(IsMember: true));
        A.CallTo(() => _messageReads.GetHistoryAsync(
                _serverId,
                _channelId,
                null,
                51,
                A<CancellationToken>._))
            .Returns(records);

        var result = await _queries.GetHistoryAsync(
            _serverId,
            _channelId,
            null,
            50,
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Items, Has.Count.EqualTo(50));
        Assert.That(result.Value.HasMore, Is.True);
        Assert.That(result.Value.NextCursor, Is.Not.Null);

        Assert.That(CursorToken.TryDecode(result.Value.NextCursor, out var next), Is.True);
        Assert.That(next.CreatedAt, Is.EqualTo(records[49].CreatedAt));
        Assert.That(next.Id, Is.EqualTo(records[49].Id));
    }

    [Test]
    public async Task GetHistoryAsync_WhenCursorInvalid_ReturnsValidationError()
    {
        A.CallTo(() => _channels.GetAccessAsync(_serverId, _channelId, _userId, A<CancellationToken>._))
            .Returns(new ChannelAccess(IsMember: true));

        var result = await _queries.GetHistoryAsync(
            _serverId,
            _channelId,
            "not-a-cursor",
            50,
            CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.InvalidCursor));
        A.CallTo(() => _messageReads.GetHistoryAsync(
                A<Guid>._, A<Guid>._, A<(DateTimeOffset, Guid)?>._, A<int>._, A<CancellationToken>._))
            .MustNotHaveHappened();
    }

    [Test]
    public async Task GetHistoryAsync_WhenLimitTooLarge_ClampsToMaximum()
    {
        A.CallTo(() => _channels.GetAccessAsync(_serverId, _channelId, _userId, A<CancellationToken>._))
            .Returns(new ChannelAccess(IsMember: true));
        A.CallTo(() => _messageReads.GetHistoryAsync(
                _serverId,
                _channelId,
                null,
                101,
                A<CancellationToken>._))
            .Returns(Array.Empty<ChannelMessageRecord>());

        var result = await _queries.GetHistoryAsync(
            _serverId,
            _channelId,
            null,
            1000,
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        A.CallTo(() => _messageReads.GetHistoryAsync(
                _serverId, _channelId, null, 101, A<CancellationToken>._))
            .MustHaveHappenedOnceExactly();
    }
}
