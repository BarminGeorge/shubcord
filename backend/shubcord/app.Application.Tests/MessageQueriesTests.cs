using app.Application.Abstractions;
using app.Application.Abstractions.Repositories.Read;
using app.Application.Errors;
using app.Application.Models;
using app.Application.Pagination;
using app.Application.Queries;
using app.Domain.Errors;
using FakeItEasy;
using FluentResults;
using NUnit.Framework;

namespace app.Application.Tests;

[TestFixture]
public class MessageQueriesTests
{
    private IChannelMessageReadRepository messageReads = null!;
    private IAccessService access = null!;
    private readonly ICursorCodec cursorCodec = new CursorCodec();
    private MessageQueries queries = null!;

    private readonly Guid userId = Guid.NewGuid();
    private readonly Guid serverId = Guid.NewGuid();
    private readonly Guid channelId = Guid.NewGuid();
    private readonly DateTimeOffset now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [SetUp]
    public void SetUp()
    {
        messageReads = A.Fake<IChannelMessageReadRepository>();
        access = A.Fake<IAccessService>();

        A.CallTo(() => access.EnsureChannelMemberAsync(serverId, channelId, A<CancellationToken>._))
            .Returns(Result.Ok());

        queries = new MessageQueries(messageReads, access, new CursorPageReader(cursorCodec));
    }

    [Test]
    public async Task GetHistoryAsync_WhenCallerIsNotChannelMember_ReturnsAccessError()
    {
        A.CallTo(() => access.EnsureChannelMemberAsync(serverId, channelId, A<CancellationToken>._))
            .Returns(Result.Fail(DomainErrors.MembershipRequired));

        var result = await queries.GetHistoryAsync(
            serverId,
            channelId,
            null,
            50,
            CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MembershipRequired));
        A.CallTo(() => messageReads.GetHistoryAsync(A<Guid>._, A<Guid>._, A<CursorPageQuery>._))
            .MustNotHaveHappened();
    }

    [Test]
    public async Task GetHistoryAsync_DecodesCursorAndPassesLimitPlusOne()
    {
        var cursorId = Guid.NewGuid();
        var cursorTime = now.AddMinutes(-5);
        var cursor = cursorCodec.Encode((cursorTime, cursorId));

        A.CallTo(() => messageReads.GetHistoryAsync(
                serverId,
                channelId,
                A<CursorPageQuery>.That.Matches(query =>
                    query.After.HasValue
                    && query.After.Value.CursorAt == cursorTime
                    && query.After.Value.Id == cursorId
                    && query.Take == 51)))
            .Returns(Array.Empty<ChannelMessageRecord>());

        var result = await queries.GetHistoryAsync(
            serverId,
            channelId,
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
                channelId,
                serverId,
                userId,
                "User",
                "Hello",
                now.AddMinutes(-index),
                null,
                null,
                1))
            .ToArray();

        A.CallTo(() => messageReads.GetHistoryAsync(
                serverId,
                channelId,
                A<CursorPageQuery>.That.Matches(query => query.After == null && query.Take == 51)))
            .Returns(records);

        var result = await queries.GetHistoryAsync(
            serverId,
            channelId,
            null,
            50,
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Items, Has.Count.EqualTo(50));
        Assert.That(result.Value.HasMore, Is.True);
        Assert.That(result.Value.NextCursor, Is.Not.Null);

        Assert.That(cursorCodec.TryDecode(result.Value.NextCursor, out var next), Is.True);
        Assert.That(next.CursorAt, Is.EqualTo(records[49].CreatedAt));
        Assert.That(next.Id, Is.EqualTo(records[49].Id));
    }

    [Test]
    public async Task GetHistoryAsync_WhenCursorInvalid_ReturnsValidationError()
    {
        var result = await queries.GetHistoryAsync(
            serverId,
            channelId,
            "not-a-cursor",
            50,
            CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.InvalidCursor));
        A.CallTo(() => messageReads.GetHistoryAsync(
                A<Guid>._, A<Guid>._, A<CursorPageQuery>._))
            .MustNotHaveHappened();
    }

    [Test]
    public async Task GetHistoryAsync_WhenLimitTooLarge_ClampsToMaximum()
    {
        A.CallTo(() => messageReads.GetHistoryAsync(
                serverId,
                channelId,
                A<CursorPageQuery>.That.Matches(query => query.After == null && query.Take == 101)))
            .Returns(Array.Empty<ChannelMessageRecord>());

        var result = await queries.GetHistoryAsync(
            serverId,
            channelId,
            null,
            1000,
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        A.CallTo(() => messageReads.GetHistoryAsync(
                serverId, channelId, A<CursorPageQuery>.That.Matches(query => query.Take == 101)))
            .MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task GetHistoryAsync_WhenCursorIsWhitespace_ReturnsFirstPage()
    {
        A.CallTo(() => messageReads.GetHistoryAsync(
                serverId,
                channelId,
                A<CursorPageQuery>.That.Matches(query => query.After == null && query.Take == 51)))
            .Returns(Array.Empty<ChannelMessageRecord>());

        var result = await queries.GetHistoryAsync(
            serverId,
            channelId,
            " ",
            50,
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        A.CallTo(() => messageReads.GetHistoryAsync(
                serverId,
                channelId,
                A<CursorPageQuery>.That.Matches(query => query.After == null && query.Take == 51)))
            .MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task GetHistoryAsync_WhenLimitIsNonPositive_UsesDefaultSize()
    {
        A.CallTo(() => messageReads.GetHistoryAsync(
                serverId,
                channelId,
                A<CursorPageQuery>.That.Matches(query => query.After == null && query.Take == 51)))
            .Returns(Array.Empty<ChannelMessageRecord>());

        var result = await queries.GetHistoryAsync(
            serverId,
            channelId,
            null,
            0,
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        A.CallTo(() => messageReads.GetHistoryAsync(
                serverId,
                channelId,
                A<CursorPageQuery>.That.Matches(query => query.After == null && query.Take == 51)))
            .MustHaveHappenedOnceExactly();
    }
}
