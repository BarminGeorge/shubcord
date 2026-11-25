using app.Application.Abstractions;
using app.Application.Abstractions.Repositories.Read;
using app.Application.Errors;
using app.Application.Models;
using app.Application.Queries;
using app.Domain.Errors;
using FakeItEasy;
using FluentResults;
using NUnit.Framework;

namespace app.Application.Tests;

[TestFixture]
public class ChannelQueriesTests
{
    private IServerChannelReadRepository channelReads = null!;
    private IAccessService access = null!;
    private ChannelQueries queries = null!;

    private readonly Guid serverId = Guid.NewGuid();
    private readonly DateTimeOffset now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [SetUp]
    public void SetUp()
    {
        channelReads = A.Fake<IServerChannelReadRepository>();
        access = A.Fake<IAccessService>();

        queries = new ChannelQueries(channelReads, access);
    }

    [Test]
    public async Task GetByServerIdAsync_WhenCallerIsNotMember_ReturnsMembershipRequired()
    {
        A.CallTo(() => access.EnsureMemberAsync(serverId, A<CancellationToken>._))
            .Returns(Result.Fail(DomainErrors.MembershipRequired));

        var result = await queries.GetByServerIdAsync(serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MembershipRequired));
    }

    [Test]
    public async Task GetByServerIdAsync_WhenServerNotFound_ReturnsResourceNotFound()
    {
        A.CallTo(() => access.EnsureMemberAsync(serverId, A<CancellationToken>._))
            .Returns(Result.Fail(ApplicationErrors.ResourceNotFound));

        var result = await queries.GetByServerIdAsync(serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.ResourceNotFound));
    }

    [Test]
    public async Task GetByServerIdAsync_WhenCallerIsMember_ReturnsChannels()
    {
        var channel = new ServerChannelRecord(Guid.NewGuid(), serverId, "general", now);

        A.CallTo(() => access.EnsureMemberAsync(serverId, A<CancellationToken>._))
            .Returns(Result.Ok());
        A.CallTo(() => channelReads.GetByServerIdAsync(serverId, A<CancellationToken>._))
            .Returns([channel]);

        var result = await queries.GetByServerIdAsync(serverId, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value, Has.Count.EqualTo(1));
        Assert.That(result.Value[0], Is.EqualTo(channel));
    }
}
