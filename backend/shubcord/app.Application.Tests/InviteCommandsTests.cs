using app.Application.Abstractions;
using app.Application.Abstractions.Repositories.Write;
using app.Application.Commands;
using app.Application.Exceptions;
using app.Application.Services;
using app.Domain.Errors;
using app.Domain.Invites;
using app.Domain.Servers;
using FakeItEasy;
using NUnit.Framework;

namespace app.Application.Tests;

[TestFixture]
public class InviteCommandsTests
{
    private IServerRepository _servers = null!;
    private IServerMemberRepository _members = null!;
    private IInviteRepository _invites = null!;
    private IAccessService _access = null!;
    private ICurrentUser _currentUser = null!;
    private TimeProvider _timeProvider = null!;
    private IUnitOfWork _unitOfWork = null!;
    private InviteCommands _commands = null!;

    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _ownerId = Guid.NewGuid();
    private readonly Guid _serverId = Guid.NewGuid();
    private readonly DateTimeOffset _now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [SetUp]
    public void SetUp()
    {
        _servers = A.Fake<IServerRepository>();
        _members = A.Fake<IServerMemberRepository>();
        _invites = A.Fake<IInviteRepository>();
        _currentUser = A.Fake<ICurrentUser>();
        _timeProvider = A.Fake<TimeProvider>();
        _unitOfWork = A.Fake<IUnitOfWork>();

        A.CallTo(() => _currentUser.UserId).Returns(_userId);
        A.CallTo(() => _timeProvider.GetUtcNow()).Returns(_now);

        _access = new AccessService(
            _servers,
            A.Fake<IChannelRepository>(),
            A.Fake<IMessageRepository>(),
            _currentUser);
        _commands = new InviteCommands(
            _members,
            _invites,
            _access,
            _currentUser,
            _timeProvider,
            _unitOfWork);
    }

    [Test]
    public async Task CreateAsync_WhenCallerIsNotOwner_ReturnsOwnerRequired()
    {
        var server = Server.Create(_serverId, _ownerId, "Server", Guid.NewGuid(), _now).Server;
        A.CallTo(() => _servers.GetByIdAsync(_serverId, A<CancellationToken>._)).Returns(server);

        var result = await _commands.CreateAsync(_serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.OwnerRequired));
        A.CallTo(() => _invites.Add(A<Invite>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task CreateAsync_WhenCallerIsOwner_CreatesInviteWithCodeAndSaves()
    {
        var server = Server.Create(_serverId, _userId, "Server", Guid.NewGuid(), _now).Server;
        A.CallTo(() => _servers.GetByIdAsync(_serverId, A<CancellationToken>._)).Returns(server);

        var result = await _commands.CreateAsync(_serverId, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Code.Length, Is.EqualTo(10));
        Assert.That(result.Value.ExpiresAt, Is.EqualTo(_now.AddDays(7)));
        A.CallTo(() => _invites.Add(A<Invite>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => _unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task CreateAsync_WhenCodeCollides_RetriesGeneration()
    {
        var server = Server.Create(_serverId, _userId, "Server", Guid.NewGuid(), _now).Server;
        A.CallTo(() => _servers.GetByIdAsync(_serverId, A<CancellationToken>._)).Returns(server);
        A.CallTo(() => _unitOfWork.SaveChangesAsync(A<CancellationToken>._))
            .Throws(new UniqueConstraintViolationException(
                PersistenceConstraint.InviteCode,
                new InvalidOperationException()))
            .Once()
            .Then.Returns(Task.CompletedTask);

        var result = await _commands.CreateAsync(_serverId, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        A.CallTo(() => _invites.Add(A<Invite>._)).MustHaveHappenedTwiceExactly();
        A.CallTo(() => _unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustHaveHappenedTwiceExactly();
    }

    [Test]
    public async Task JoinAsync_WhenInviteNotFound_ReturnsInviteNotFound()
    {
        A.CallTo(() => _invites.GetByCodeAsync("NOTFOUND12", A<CancellationToken>._)).Returns((Invite?)null);

        var result = await _commands.JoinAsync("NOTFOUND12", CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.InviteNotFound));
    }

    [Test]
    public async Task JoinAsync_WhenInviteIsExpired_ReturnsInviteExpired()
    {
        var invite = Invite.Create(Guid.NewGuid(), _serverId, _ownerId, "EXPIRED123", _now.AddDays(-8));
        A.CallTo(() => _invites.GetByCodeAsync("EXPIRED123", A<CancellationToken>._)).Returns(invite);

        var result = await _commands.JoinAsync("EXPIRED123", CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.InviteExpired));
    }

    [Test]
    public async Task JoinAsync_WhenAlreadyMember_ReturnsExistingWithoutNewSaveOrEvent()
    {
        var invite = Invite.Create(Guid.NewGuid(), _serverId, _ownerId, "VALIDCODE1", _now);
        var existing = ServerMember.Create(_serverId, _userId, _now.AddDays(-1));

        A.CallTo(() => _invites.GetByCodeAsync("VALIDCODE1", A<CancellationToken>._)).Returns(invite);
        A.CallTo(() => _members.GetAsync(_serverId, _userId, A<CancellationToken>._)).Returns(existing);

        var result = await _commands.JoinAsync("VALIDCODE1", CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value, Is.SameAs(existing));
        A.CallTo(() => _members.Add(A<ServerMember>._)).MustNotHaveHappened();
        A.CallTo(() => _unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task JoinAsync_WhenConcurrentJoin_ReturnsExistingMembershipWithoutNewEventOrSave()
    {
        var invite = Invite.Create(Guid.NewGuid(), _serverId, _ownerId, "VALIDCODE1", _now);
        var existingFromConcurrent = ServerMember.Create(_serverId, _userId, _now);

        A.CallTo(() => _invites.GetByCodeAsync("VALIDCODE1", A<CancellationToken>._)).Returns(invite);
        A.CallTo(() => _members.GetAsync(_serverId, _userId, A<CancellationToken>._))
            .ReturnsNextFromSequence(null, existingFromConcurrent);
        A.CallTo(() => _members.Add(A<ServerMember>._)).DoesNothing();
        A.CallTo(() => _unitOfWork.SaveChangesAsync(A<CancellationToken>._))
            .Throws(new UniqueConstraintViolationException(
                PersistenceConstraint.ServerMember,
                new InvalidOperationException()));

        var result = await _commands.JoinAsync("VALIDCODE1", CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value, Is.SameAs(existingFromConcurrent));
        A.CallTo(() => _members.Add(A<ServerMember>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => _unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task JoinAsync_WhenFirstJoin_AddsMemberAndSavesOnce()
    {
        var invite = Invite.Create(Guid.NewGuid(), _serverId, _ownerId, "VALIDCODE1", _now);

        A.CallTo(() => _invites.GetByCodeAsync("VALIDCODE1", A<CancellationToken>._)).Returns(invite);
        A.CallTo(() => _members.GetAsync(_serverId, _userId, A<CancellationToken>._)).Returns((ServerMember?)null);

        var result = await _commands.JoinAsync("VALIDCODE1", CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.UserId, Is.EqualTo(_userId));
        A.CallTo(() => _members.Add(A<ServerMember>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => _unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustHaveHappenedOnceExactly();
    }
}
