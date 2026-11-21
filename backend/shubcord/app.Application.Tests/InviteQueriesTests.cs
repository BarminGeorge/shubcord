using app.Application.Abstractions;
using app.Application.Abstractions.Repositories.Read;
using app.Application.Models;
using app.Application.Queries;
using app.Domain.Errors;
using FakeItEasy;
using FluentResults;
using NUnit.Framework;

namespace app.Application.Tests;

[TestFixture]
public class InviteQueriesTests
{
    private IServerInviteReadRepository inviteReads = null!;
    private IAccessService access = null!;
    private InviteQueries queries = null!;

    private readonly Guid userId = Guid.NewGuid();
    private readonly Guid serverId = Guid.NewGuid();
    private readonly DateTimeOffset now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [SetUp]
    public void SetUp()
    {
        inviteReads = A.Fake<IServerInviteReadRepository>();
        access = A.Fake<IAccessService>();

        queries = new InviteQueries(inviteReads, access);
    }

    [Test]
    public async Task GetByServerIdAsync_WhenCallerIsNotOwner_ReturnsOwnerRequired()
    {
        A.CallTo(() => access.EnsureOwnerAsync(serverId, A<CancellationToken>._))
            .Returns(Result.Fail(DomainErrors.OwnerRequired));

        var result = await queries.GetByServerIdAsync(serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.OwnerRequired));
    }

    [Test]
    public async Task GetByServerIdAsync_WhenCallerIsOwner_ReturnsInvites()
    {
        var invite = new ServerInviteRecord(Guid.NewGuid(), serverId, userId, "User", now, now.AddDays(7));
        A.CallTo(() => access.EnsureOwnerAsync(serverId, A<CancellationToken>._))
            .Returns(Result.Ok());
        A.CallTo(() => inviteReads.GetByServerIdAsync(serverId, A<CancellationToken>._))
            .Returns([invite]);

        var result = await queries.GetByServerIdAsync(serverId, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value, Has.Count.EqualTo(1));
        Assert.That(result.Value[0], Is.EqualTo(invite));
    }
}
