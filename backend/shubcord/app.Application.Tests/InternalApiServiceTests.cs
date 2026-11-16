using app.Application.Services;
using app.Domain.Channels;
using app.Domain.Errors;
using app.Application.Abstractions;
using app.Application.Abstractions.Repositories;
using app.Application.Abstractions.Services;
using app.Domain.Servers;
using app.Domain.UserProfiles;
using FakeItEasy;
using NUnit.Framework;

namespace app.Application.Tests;

[TestFixture]
public class InternalApiServiceTests
{
    private IUserProfileRepository _profiles = null!;
    private IServerRepository _servers = null!;
    private IServerMemberRepository _members = null!;
    private IChannelRepository _channels = null!;
    private InternalApiService _service = null!;

    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _serverId = Guid.NewGuid();
    private readonly DateTimeOffset _now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [SetUp]
    public void SetUp()
    {
        _profiles = A.Fake<IUserProfileRepository>();
        _servers = A.Fake<IServerRepository>();
        _members = A.Fake<IServerMemberRepository>();
        _channels = A.Fake<IChannelRepository>();

        _service = new InternalApiService(_profiles, _servers, _members, _channels);
    }

    [Test]
    public async Task ResolveUserAsync_WhenNotFound_ReturnsResourceNotFound()
    {
        A.CallTo(() => _profiles.GetByIdentityAsync("https://idp", "unknown", A<CancellationToken>._))
            .Returns((UserProfile?)null);

        var result = await _service.ResolveUserAsync("https://idp", "unknown", CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.ResourceNotFound));
    }

    [Test]
    public async Task ResolveUserAsync_WhenFound_ReturnsUserId()
    {
        var profile = UserProfile.Create(_userId, "https://idp", "user-1", "Name", _now);
        A.CallTo(() => _profiles.GetByIdentityAsync("https://idp", "user-1", A<CancellationToken>._))
            .Returns(profile);

        var result = await _service.ResolveUserAsync("https://idp", "user-1", CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value, Is.EqualTo(_userId));
    }

    [Test]
    public async Task GetMemberStatusAsync_ReturnsCorrectFlags()
    {
        var server = Server.Create(_serverId, _userId, "Server", Guid.NewGuid(), _now).Server;
        A.CallTo(() => _servers.GetByIdAsync(_serverId, A<CancellationToken>._)).Returns(server);
        A.CallTo(() => _members.IsMemberAsync(_serverId, _userId, A<CancellationToken>._)).Returns(true);

        var result = await _service.GetMemberStatusAsync(_serverId, _userId, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.IsMember, Is.True);
        Assert.That(result.Value.IsOwner, Is.True);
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
