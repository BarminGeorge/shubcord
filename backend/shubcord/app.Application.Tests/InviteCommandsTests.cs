using app.Application.Abstractions;
using app.Application.Abstractions.Repositories.Write;
using app.Application.Commands;
using app.Application.Errors;
using app.Domain.Errors;
using app.Domain.Invites;
using app.Domain.Servers;
using FakeItEasy;
using FluentResults;
using NUnit.Framework;

namespace app.Application.Tests;

[TestFixture]
public class InviteCommandsTests
{
    private IServerMemberRepository members = null!;
    private IInviteRepository invites = null!;
    private IAccessService access = null!;
    private ICurrentUserProfile currentUser = null!;
    private TimeProvider timeProvider = null!;
    private IUnitOfWork unitOfWork = null!;
    private InviteCommands commands = null!;

    private readonly Guid userId = Guid.NewGuid();
    private readonly Guid ownerId = Guid.NewGuid();
    private readonly Guid serverId = Guid.NewGuid();
    private readonly DateTimeOffset now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [SetUp]
    public void SetUp()
    {
        members = A.Fake<IServerMemberRepository>();
        invites = A.Fake<IInviteRepository>();
        access = A.Fake<IAccessService>();
        currentUser = new StubCurrentUserProfile(userId);
        timeProvider = A.Fake<TimeProvider>();
        unitOfWork = A.Fake<IUnitOfWork>();

        A.CallTo(() => timeProvider.GetUtcNow()).Returns(now);
        A.CallTo(() => access.EnsureOwnerAsync(serverId, A<CancellationToken>._)).Returns(Result.Ok());

        commands = new InviteCommands(
            members,
            invites,
            access,
            currentUser,
            timeProvider,
            unitOfWork);
    }

    [Test]
    public async Task CreateAsync_WhenCallerIsNotOwner_ReturnsOwnerRequired()
    {
        A.CallTo(() => access.EnsureOwnerAsync(serverId, A<CancellationToken>._))
            .Returns(Result.Fail(DomainErrors.OwnerRequired));

        var result = await commands.CreateAsync(serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.OwnerRequired));
        A.CallTo(() => invites.Add(A<Invite>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task CreateAsync_WhenCurrentUserFails_ReturnsUserError()
    {
        var failingCommands = new InviteCommands(
            members,
            invites,
            access,
            StubCurrentUserProfile.Failed(ApplicationErrors.UserProfileCreationConflict),
            timeProvider,
            unitOfWork);

        var result = await failingCommands.CreateAsync(serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.UserProfileCreationConflict));
        A.CallTo(() => invites.Add(A<Invite>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task CreateAsync_WhenCallerIsOwner_CreatesInviteWithCodeAndSaves()
    {
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._)).Returns(Result.Ok());

        var result = await commands.CreateAsync(serverId, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Code, Has.Length.EqualTo(10));
        Assert.That(result.Value.ExpiresAt, Is.EqualTo(now.AddDays(7)));
        A.CallTo(() => invites.Add(A<Invite>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task CreateAsync_WhenCodeCollides_ReturnsInviteCodeGenerationFailed()
    {
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._))
            .Returns(Result.Fail(new PersistenceConflictError(PersistenceConstraint.InviteCode)));

        var result = await commands.CreateAsync(serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.InviteCodeGenerationFailed));
        A.CallTo(() => invites.Add(A<Invite>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task JoinAsync_WhenCurrentUserFails_ReturnsUserError()
    {
        var failingCommands = new InviteCommands(
            members,
            invites,
            access,
            StubCurrentUserProfile.Failed(ApplicationErrors.UserProfileCreationConflict),
            timeProvider,
            unitOfWork);

        var result = await failingCommands.JoinAsync("VALIDCODE1", CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.UserProfileCreationConflict));
    }

    [Test]
    public async Task JoinAsync_WhenInviteNotFound_ReturnsInviteNotFound()
    {
        A.CallTo(() => invites.GetByCodeAsync("NOTFOUND12", A<CancellationToken>._)).Returns((Invite?)null);

        var result = await commands.JoinAsync("  NOTFOUND12  ", CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.InviteNotFound));
    }

    [Test]
    public async Task JoinAsync_WhenCodeIsNull_NormalizesToEmptyAndReturnsInviteNotFound()
    {
        A.CallTo(() => invites.GetByCodeAsync(string.Empty, A<CancellationToken>._)).Returns((Invite?)null);

        var result = await commands.JoinAsync(null!, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.InviteNotFound));
    }

    [Test]
    public async Task JoinAsync_WhenInviteIsExpired_ReturnsInviteExpired()
    {
        var invite = Invite.Create(Guid.NewGuid(), serverId, ownerId, "EXPIRED123", now.AddDays(-8));
        A.CallTo(() => invites.GetByCodeAsync("EXPIRED123", A<CancellationToken>._)).Returns(invite);
        A.CallTo(() => members.GetAsync(serverId, userId, A<CancellationToken>._)).Returns((ServerMember?)null);

        var result = await commands.JoinAsync("EXPIRED123", CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.InviteExpired));
    }

    [Test]
    public async Task JoinAsync_WhenAlreadyMember_ReturnsExistingWithoutNewSaveOrEvent()
    {
        var invite = Invite.Create(Guid.NewGuid(), serverId, ownerId, "VALIDCODE1", now);
        var existing = ServerMember.Create(serverId, userId, now.AddDays(-1));

        A.CallTo(() => invites.GetByCodeAsync("VALIDCODE1", A<CancellationToken>._)).Returns(invite);
        A.CallTo(() => members.GetAsync(serverId, userId, A<CancellationToken>._)).Returns(existing);

        var result = await commands.JoinAsync("VALIDCODE1", CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value, Is.SameAs(existing));
        A.CallTo(() => members.Add(A<ServerMember>._)).MustNotHaveHappened();
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task JoinAsync_WhenConcurrentJoin_ReturnsMembershipAlreadyExists()
    {
        var invite = Invite.Create(Guid.NewGuid(), serverId, ownerId, "VALIDCODE1", now);

        A.CallTo(() => invites.GetByCodeAsync("VALIDCODE1", A<CancellationToken>._)).Returns(invite);
        A.CallTo(() => members.GetAsync(serverId, userId, A<CancellationToken>._)).Returns((ServerMember?)null);
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._))
            .Returns(Result.Fail(new PersistenceConflictError(PersistenceConstraint.ServerMember)));

        var result = await commands.JoinAsync("VALIDCODE1", CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.MembershipAlreadyExists));
        A.CallTo(() => members.Add(A<ServerMember>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task JoinAsync_WhenFirstJoin_AddsMemberAndSavesOnce()
    {
        var invite = Invite.Create(Guid.NewGuid(), serverId, ownerId, "VALIDCODE1", now);

        A.CallTo(() => invites.GetByCodeAsync("VALIDCODE1", A<CancellationToken>._)).Returns(invite);
        A.CallTo(() => members.GetAsync(serverId, userId, A<CancellationToken>._)).Returns((ServerMember?)null);
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._)).Returns(Result.Ok());

        var result = await commands.JoinAsync("VALIDCODE1", CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.UserId, Is.EqualTo(userId));
        A.CallTo(() => members.Add(A<ServerMember>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustHaveHappenedOnceExactly();
    }
}
