using app.Application.Abstractions;
using app.Application.Abstractions.Repositories.Write;
using app.Application.Commands;
using app.Application.Errors;
using app.Application.Models;
using app.Domain.Channels;
using app.Domain.Errors;
using app.Domain.Servers;
using FakeItEasy;
using FluentResults;
using NUnit.Framework;

namespace app.Application.Tests;

[TestFixture]
public class ServerCommandsTests
{
    private IServerRepository servers = null!;
    private IServerMemberRepository members = null!;
    private IChannelRepository channels = null!;
    private IAccessService access = null!;
    private ICurrentUserProfile currentUser = null!;
    private TimeProvider timeProvider = null!;
    private IUnitOfWork unitOfWork = null!;
    private ServerCommands commands = null!;

    private readonly Guid userId = Guid.NewGuid();
    private readonly Guid serverId = Guid.NewGuid();
    private readonly DateTimeOffset now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [SetUp]
    public void SetUp()
    {
        servers = A.Fake<IServerRepository>();
        members = A.Fake<IServerMemberRepository>();
        channels = A.Fake<IChannelRepository>();
        access = A.Fake<IAccessService>();
        currentUser = new StubCurrentUserProfile(userId);
        timeProvider = A.Fake<TimeProvider>();
        unitOfWork = A.Fake<IUnitOfWork>();

        A.CallTo(() => timeProvider.GetUtcNow()).Returns(now);

        commands = new ServerCommands(
            servers,
            members,
            channels,
            access,
            currentUser,
            timeProvider,
            unitOfWork);
    }

    [Test]
    public async Task CreateAsync_WhenCurrentUserFails_ReturnsUserError()
    {
        var failingCommands = new ServerCommands(
            servers,
            members,
            channels,
            access,
            StubCurrentUserProfile.Failed(ApplicationErrors.UserProfileCreationConflict),
            timeProvider,
            unitOfWork);

        var result = await failingCommands.CreateAsync("My Server", CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.UserProfileCreationConflict));
        A.CallTo(() => servers.Add(A<Server>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task CreateAsync_TrimsNameCreatesServerMemberAndChannel_AndSaves()
    {
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._)).Returns(Result.Ok());

        var result = await commands.CreateAsync("  My Server  ", CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.OwnerId, Is.EqualTo(userId));
        Assert.That(result.Value.Name, Is.EqualTo("My Server"));

        A.CallTo(() => servers.Add(A<Server>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => members.Add(A<ServerMember>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => channels.Add(A<Channel>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task CreateAsync_WhenNameIsNull_NormalizesToEmptyString()
    {
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._)).Returns(Result.Ok());

        var result = await commands.CreateAsync(null!, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Name, Is.EqualTo(string.Empty));
    }

    [Test]
    public async Task LeaveAsync_WhenAccessFails_ReturnsAccessError()
    {
        A.CallTo(() => access.GetMembershipForLeaveAsync(serverId, A<CancellationToken>._))
            .Returns(Result.Fail<ServerLeaveAccess>(DomainErrors.MembershipRequired));

        var result = await commands.LeaveAsync(serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MembershipRequired));
        A.CallTo(() => members.Remove(A<ServerMember>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task LeaveAsync_WhenOwnerTriesToLeave_ReturnsOwnerCannotLeave()
    {
        var server = Server.Create(serverId, userId, "Owner Server", now);
        var member = ServerMember.Create(serverId, userId, now);

        A.CallTo(() => access.GetMembershipForLeaveAsync(serverId, A<CancellationToken>._))
            .Returns(Result.Ok(new ServerLeaveAccess(server, member)));

        var result = await commands.LeaveAsync(serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.OwnerCannotLeave));
        A.CallTo(() => members.Remove(A<ServerMember>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task LeaveAsync_WhenMemberLeaves_RemovesAndSaves()
    {
        var ownerId = Guid.NewGuid();
        var server = Server.Create(serverId, ownerId, "Server", now);
        var member = ServerMember.Create(serverId, userId, now);

        A.CallTo(() => access.GetMembershipForLeaveAsync(serverId, A<CancellationToken>._))
            .Returns(Result.Ok(new ServerLeaveAccess(server, member)));
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._)).Returns(Result.Ok());

        var result = await commands.LeaveAsync(serverId, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        A.CallTo(() => members.Remove(member)).MustHaveHappenedOnceExactly();
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustHaveHappenedOnceExactly();
    }
}
