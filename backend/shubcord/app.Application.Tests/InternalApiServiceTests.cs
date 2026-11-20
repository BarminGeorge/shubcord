using app.Application.Errors;
using app.Application.Models;
using app.Application.Services;
using app.Domain.Channels;
using app.Application.Abstractions;
using app.Application.Abstractions.Repositories.Read;
using app.Application.Abstractions.Repositories.Write;
using app.Domain.Servers;
using FakeItEasy;
using NUnit.Framework;

namespace app.Application.Tests;

[TestFixture]
public class InternalApiServiceTests
{
    private IUserProfileReadRepository _profiles = null!;
    private IServerRepository _servers = null!;
    private IServerMemberReadRepository _members = null!;
    private IChannelRepository _channels = null!;
    private InternalApiService _service = null!;

    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _serverId = Guid.NewGuid();
    private readonly DateTimeOffset _now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [SetUp]
    public void SetUp()
    {
        _profiles = A.Fake<IUserProfileReadRepository>();
        _servers = A.Fake<IServerRepository>();
        _members = A.Fake<IServerMemberReadRepository>();
        _channels = A.Fake<IChannelRepository>();

        _service = new InternalApiService(_profiles, _servers, _members, _channels);
    }

    [Test]
    public async Task ResolveUserAsync_WhenNotFound_ReturnsResourceNotFound()
    {
        A.CallTo(() => _profiles.GetByIdentityAsync("https://idp", "unknown", A<CancellationToken>._))
            .Returns((UserProfileRecord?)null);

        var result = await _service.ResolveUserAsync("https://idp", "unknown", CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.ResourceNotFound));
    }

    [Test]
    public async Task ResolveUserAsync_WhenFound_ReturnsUserId()
    {
        var profile = new UserProfileRecord(_userId, "https://idp", "user-1", "Name", _now);
        A.CallTo(() => _profiles.GetByIdentityAsync("https://idp", "user-1", A<CancellationToken>._))
            .Returns(profile);

        var result = await _service.ResolveUserAsync("https://idp", "user-1", CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value, Is.EqualTo(_userId));
    }

    [Test]
    public async Task GetMemberStatusAsync_ReturnsCorrectFlags()
    {
        var server = Server.Create(_serverId, _userId, "Server", _now);
        var member = ServerMember.Create(_serverId, _userId, _now);
        A.CallTo(() => _servers.GetWithMembershipAsync(_serverId, _userId, A<CancellationToken>._))
            .Returns(new ServerMembership(server, member));

        var result = await _service.GetMemberStatusAsync(_serverId, _userId, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.IsMember, Is.True);
        Assert.That(result.Value.IsOwner, Is.True);
    }

    [Test]
    public async Task GetMemberStatusAsync_WhenServerNotFound_ReturnsResourceNotFound()
    {
        A.CallTo(() => _servers.GetWithMembershipAsync(_serverId, _userId, A<CancellationToken>._))
            .Returns((ServerMembership?)null);

        var result = await _service.GetMemberStatusAsync(_serverId, _userId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.ResourceNotFound));
    }

    [Test]
    public async Task GetChannelAsync_WhenFound_ReturnsChannel()
    {
        var channel = Channel.Create(Guid.NewGuid(), _serverId, "general", _userId, _now);
        A.CallTo(() => _channels.GetByIdAsync(_serverId, channel.Id, A<CancellationToken>._)).Returns(channel);

        var result = await _service.GetChannelAsync(_serverId, channel.Id, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Id, Is.EqualTo(channel.Id));
    }
}
