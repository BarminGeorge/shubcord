using System.Text.Json;
using app.Application.Abstractions;
using app.Application.Abstractions.Repositories;
using app.Application.Abstractions.Services;
using app.Application.Models;
using app.Application.Services;
using app.Domain.Channels;
using app.Domain.Errors;
using app.Domain.Servers;
using FakeItEasy;
using NUnit.Framework;

namespace app.Application.Tests;

[TestFixture]
public class ServerServiceTests
{
    private IServerRepository _servers = null!;
    private IServerMemberRepository _members = null!;
    private IChannelRepository _channels = null!;
    private IAuditRepository _audit = null!;
    private IAccessService _access = null!;
    private ICurrentUser _currentUser = null!;
    private TimeProvider _timeProvider = null!;
    private IUnitOfWork _unitOfWork = null!;
    private ServerService _service = null!;

    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _serverId = Guid.NewGuid();
    private readonly DateTimeOffset _now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [SetUp]
    public void SetUp()
    {
        _servers = A.Fake<IServerRepository>();
        _members = A.Fake<IServerMemberRepository>();
        _channels = A.Fake<IChannelRepository>();
        _audit = A.Fake<IAuditRepository>();
        _currentUser = A.Fake<ICurrentUser>();
        _timeProvider = A.Fake<TimeProvider>();
        _unitOfWork = A.Fake<IUnitOfWork>();

        A.CallTo(() => _currentUser.UserId).Returns(_userId);
        A.CallTo(() => _timeProvider.GetUtcNow()).Returns(_now);

        _access = new AccessService(_members, _currentUser);
        _service = new ServerService(
            _servers,
            _members,
            _channels,
            _audit,
            _access,
            _currentUser,
            _timeProvider,
            _unitOfWork);
    }

    [Test]
    public async Task CreateAsync_CreatesServerMemberAndChannel_AndSaves()
    {
        var result = await _service.CreateAsync("My Server", CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.OwnerId, Is.EqualTo(_userId));
        Assert.That(result.Value.Name, Is.EqualTo("My Server"));

        A.CallTo(() => _servers.Add(A<Server>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => _members.Add(A<ServerMember>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => _channels.Add(A<Channel>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => _unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task LeaveAsync_WhenOwnerTriesToLeave_ReturnsOwnerCannotLeave()
    {
        var server = Server.Create(_serverId, _userId, "Owner Server", Guid.NewGuid(), _now).Server;
        var member = ServerMember.Create(_serverId, _userId, _now);

        A.CallTo(() => _servers.GetByIdAsync(_serverId, A<CancellationToken>._)).Returns(server);
        A.CallTo(() => _members.GetAsync(_serverId, _userId, A<CancellationToken>._)).Returns(member);

        var result = await _service.LeaveAsync(_serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.OwnerCannotLeave));
        A.CallTo(() => _members.Remove(A<ServerMember>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task LeaveAsync_WhenRegularMemberLeaves_RemovesAndSaves()
    {
        var ownerId = Guid.NewGuid();
        var server = Server.Create(_serverId, ownerId, "Server", Guid.NewGuid(), _now).Server;
        var member = ServerMember.Create(_serverId, _userId, _now);

        A.CallTo(() => _servers.GetByIdAsync(_serverId, A<CancellationToken>._)).Returns(server);
        A.CallTo(() => _members.GetAsync(_serverId, _userId, A<CancellationToken>._)).Returns(member);

        var result = await _service.LeaveAsync(_serverId, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        A.CallTo(() => _members.Remove(member)).MustHaveHappenedOnceExactly();
        A.CallTo(() => _unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task GetAuditAsync_WhenUserIsNotMember_ReturnsMembershipRequired()
    {
        var server = Server.Create(_serverId, Guid.NewGuid(), "Server", Guid.NewGuid(), _now).Server;
        A.CallTo(() => _servers.GetByIdAsync(_serverId, A<CancellationToken>._)).Returns(server);
        A.CallTo(() => _members.IsMemberAsync(_serverId, _userId, A<CancellationToken>._)).Returns(false);

        var result = await _service.GetAuditAsync(_serverId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MembershipRequired));
        A.CallTo(() => _audit.GetByServerIdAsync(A<Guid>._, A<CancellationToken>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task GetAuditAsync_WhenUserIsMember_ReturnsAuditRecords()
    {
        var server = Server.Create(_serverId, Guid.NewGuid(), "Server", Guid.NewGuid(), _now).Server;
        using var payloadDoc = JsonDocument.Parse("""{"name":"Server"}""");
        var records = new List<AuditRecord>
        {
            new(
                Guid.NewGuid(),
                _serverId,
                ServerEventType.ServerCreated,
                _userId,
                _now,
                payloadDoc.RootElement.Clone())
        };

        A.CallTo(() => _servers.GetByIdAsync(_serverId, A<CancellationToken>._)).Returns(server);
        A.CallTo(() => _members.IsMemberAsync(_serverId, _userId, A<CancellationToken>._)).Returns(true);
        A.CallTo(() => _audit.GetByServerIdAsync(_serverId, A<CancellationToken>._)).Returns(records);

        var result = await _service.GetAuditAsync(_serverId, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Count, Is.EqualTo(1));
        Assert.That(result.Value[0].Type, Is.EqualTo(ServerEventType.ServerCreated));
        Assert.That(result.Value[0].Payload?.GetProperty("name").GetString(), Is.EqualTo("Server"));
    }

    [Test]
    public async Task GetAuditAsync_WhenChannelCreated_ReturnsRecordWithChannelName()
    {
        var server = Server.Create(_serverId, Guid.NewGuid(), "Server", Guid.NewGuid(), _now).Server;
        using var payloadDoc = JsonDocument.Parse("""{"name":"general"}""");
        var records = new List<AuditRecord>
        {
            new(
                Guid.NewGuid(),
                _serverId,
                ServerEventType.ChannelCreated,
                _userId,
                _now,
                payloadDoc.RootElement.Clone())
        };

        A.CallTo(() => _servers.GetByIdAsync(_serverId, A<CancellationToken>._)).Returns(server);
        A.CallTo(() => _members.IsMemberAsync(_serverId, _userId, A<CancellationToken>._)).Returns(true);
        A.CallTo(() => _audit.GetByServerIdAsync(_serverId, A<CancellationToken>._)).Returns(records);

        var result = await _service.GetAuditAsync(_serverId, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Count, Is.EqualTo(1));
        Assert.That(result.Value[0].Type, Is.EqualTo(ServerEventType.ChannelCreated));
        Assert.That(result.Value[0].Payload?.GetProperty("name").GetString(), Is.EqualTo("general"));
    }
}
