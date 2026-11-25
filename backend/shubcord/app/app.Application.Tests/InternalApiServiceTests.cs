using app.Application.Abstractions;
using app.Application.Abstractions.Commands;
using app.Application.Abstractions.Queries;
using app.Application.Abstractions.Repositories.Read;
using app.Application.Abstractions.Repositories.Write;
using app.Application.Configuration;
using app.Application.Errors;
using app.Application.Models;
using app.Application.Pagination;
using app.Application.Services;
using app.Domain.Channels;
using app.Domain.Servers;
using FakeItEasy;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace app.Application.Tests;

[TestFixture]
public class InternalApiServiceTests
{
    private IUserProfileReadRepository profiles = null!;
    private IServerRepository servers = null!;
    private IServerMemberReadRepository members = null!;
    private IChannelRepository channels = null!;
    private InternalApiService service = null!;

    private readonly Guid userId = Guid.NewGuid();
    private readonly Guid serverId = Guid.NewGuid();
    private readonly DateTimeOffset now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [SetUp]
    public void SetUp()
    {
        profiles = A.Fake<IUserProfileReadRepository>();
        servers = A.Fake<IServerRepository>();
        members = A.Fake<IServerMemberReadRepository>();
        channels = A.Fake<IChannelRepository>();

        service = new InternalApiService(profiles, servers, members, channels);
    }

    [Test]
    public async Task ResolveUserAsync_WhenNotFound_ReturnsResourceNotFound()
    {
        A.CallTo(() => profiles.GetByIdentityAsync("https://idp", "unknown", A<CancellationToken>._))
            .Returns((UserProfileRecord?)null);

        var result = await service.ResolveUserAsync("https://idp", "unknown", CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.ResourceNotFound));
    }

    [Test]
    public async Task ResolveUserAsync_WhenFound_ReturnsUserId()
    {
        var profile = new UserProfileRecord(userId, "https://idp", "user-1", "Name", now);
        A.CallTo(() => profiles.GetByIdentityAsync("https://idp", "user-1", A<CancellationToken>._))
            .Returns(profile);

        var result = await service.ResolveUserAsync("https://idp", "user-1", CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value, Is.EqualTo(userId));
    }

    [Test]
    public async Task GetUserServersAsync_WhenUserProfileNotFound_ReturnsResourceNotFound()
    {
        A.CallTo(() => profiles.GetByIdAsync(userId, A<CancellationToken>._))
            .Returns((UserProfileRecord?)null);

        var result = await service.GetUserServersAsync(userId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.ResourceNotFound));
        A.CallTo(() => members.GetServerIdsAsync(A<Guid>._, A<CancellationToken>._))
            .MustNotHaveHappened();
    }

    [Test]
    public async Task GetUserServersAsync_WhenUserProfileFound_ReturnsServerIds()
    {
        var profile = new UserProfileRecord(userId, "https://idp", "user-1", "Name", now);
        IReadOnlyList<Guid> expectedServerIds = [serverId];

        A.CallTo(() => profiles.GetByIdAsync(userId, A<CancellationToken>._)).Returns(profile);
        A.CallTo(() => members.GetServerIdsAsync(userId, A<CancellationToken>._)).Returns(expectedServerIds);

        var result = await service.GetUserServersAsync(userId, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value, Is.EqualTo(expectedServerIds));
    }

    [Test]
    public async Task GetMemberStatusAsync_WhenOwnerAndMember_ReturnsTrueForBoth()
    {
        var server = Server.Create(serverId, userId, "Server", now);
        var member = ServerMember.Create(serverId, userId, now);
        A.CallTo(() => servers.GetWithMembershipAsync(serverId, userId, A<CancellationToken>._))
            .Returns(new ServerMembership(server, member));

        var result = await service.GetMemberStatusAsync(serverId, userId, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.IsMember, Is.True);
        Assert.That(result.Value.IsOwner, Is.True);
    }

    [Test]
    public async Task GetMemberStatusAsync_WhenNonOwnerMember_ReturnsMemberOnly()
    {
        var server = Server.Create(serverId, Guid.NewGuid(), "Server", now);
        var member = ServerMember.Create(serverId, userId, now);
        A.CallTo(() => servers.GetWithMembershipAsync(serverId, userId, A<CancellationToken>._))
            .Returns(new ServerMembership(server, member));

        var result = await service.GetMemberStatusAsync(serverId, userId, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.IsMember, Is.True);
        Assert.That(result.Value.IsOwner, Is.False);
    }

    [Test]
    public async Task GetMemberStatusAsync_WhenNotMember_ReturnsFalseForBoth()
    {
        var server = Server.Create(serverId, Guid.NewGuid(), "Server", now);
        A.CallTo(() => servers.GetWithMembershipAsync(serverId, userId, A<CancellationToken>._))
            .Returns(new ServerMembership(server, null));

        var result = await service.GetMemberStatusAsync(serverId, userId, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.IsMember, Is.False);
        Assert.That(result.Value.IsOwner, Is.False);
    }

    [Test]
    public async Task GetMemberStatusAsync_WhenServerNotFound_ReturnsNoAccess()
    {
        A.CallTo(() => servers.GetWithMembershipAsync(serverId, userId, A<CancellationToken>._))
            .Returns((ServerMembership?)null);

        var result = await service.GetMemberStatusAsync(serverId, userId, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.IsMember, Is.False);
        Assert.That(result.Value.IsOwner, Is.False);
    }

    [Test]
    public async Task GetChannelAsync_WhenNotFound_ReturnsResourceNotFound()
    {
        var channelId = Guid.NewGuid();
        A.CallTo(() => channels.GetByIdAsync(serverId, channelId, A<CancellationToken>._))
            .Returns((Channel?)null);

        var result = await service.GetChannelAsync(serverId, channelId, CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.ResourceNotFound));
    }

    [Test]
    public async Task GetChannelAsync_WhenFound_ReturnsChannel()
    {
        var channel = Channel.Create(Guid.NewGuid(), serverId, "general", userId, now);
        A.CallTo(() => channels.GetByIdAsync(serverId, channel.Id, A<CancellationToken>._)).Returns(channel);

        var result = await service.GetChannelAsync(serverId, channel.Id, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Id, Is.EqualTo(channel.Id));
    }

    [Test]
    public void AddApplication_RegistersCommandsQueriesAndDirectories()
    {
        var serviceCollection = new ServiceCollection();
        serviceCollection.AddSingleton(A.Fake<ICurrentUser>());
        serviceCollection.AddSingleton(profiles);
        serviceCollection.AddSingleton(servers);
        serviceCollection.AddSingleton(members);
        serviceCollection.AddSingleton(channels);
        serviceCollection.AddSingleton(A.Fake<IServerMemberRepository>());
        serviceCollection.AddSingleton(A.Fake<IMessageRepository>());
        serviceCollection.AddSingleton(A.Fake<IInviteRepository>());
        serviceCollection.AddSingleton(A.Fake<IUserProfileRepository>());
        serviceCollection.AddSingleton(A.Fake<IUserServerReadRepository>());
        serviceCollection.AddSingleton(A.Fake<IServerJournalReadRepository>());
        serviceCollection.AddSingleton(A.Fake<IServerChannelReadRepository>());
        serviceCollection.AddSingleton(A.Fake<IChannelMessageReadRepository>());
        serviceCollection.AddSingleton(A.Fake<IServerInviteReadRepository>());
        serviceCollection.AddSingleton(A.Fake<IUnitOfWork>());
        serviceCollection.AddApplication();

        using var provider = serviceCollection.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var sp = scope.ServiceProvider;

        Assert.That(sp.GetService<ICursorCodec>(), Is.Not.Null);
        Assert.That(sp.GetService<CursorPageReader>(), Is.Not.Null);
        Assert.That(sp.GetService<IAccessService>(), Is.Not.Null);
        Assert.That(sp.GetService<ICurrentUserProfile>(), Is.Not.Null);
        Assert.That(sp.GetService<IServerCommands>(), Is.Not.Null);
        Assert.That(sp.GetService<IChannelCommands>(), Is.Not.Null);
        Assert.That(sp.GetService<IMessageCommands>(), Is.Not.Null);
        Assert.That(sp.GetService<IInviteCommands>(), Is.Not.Null);
        Assert.That(sp.GetService<IUserProfileCommands>(), Is.Not.Null);
        Assert.That(sp.GetService<IServerQueries>(), Is.Not.Null);
        Assert.That(sp.GetService<IChannelQueries>(), Is.Not.Null);
        Assert.That(sp.GetService<IMessageQueries>(), Is.Not.Null);
        Assert.That(sp.GetService<IInviteQueries>(), Is.Not.Null);
        Assert.That(sp.GetService<IUserProfileQueries>(), Is.Not.Null);

        var userDirectory = sp.GetRequiredService<IUserDirectory>();
        var serverAccessQueries = sp.GetRequiredService<IServerAccessQueries>();
        var channelDirectory = sp.GetRequiredService<IChannelDirectory>();

        Assert.That(userDirectory, Is.SameAs(serverAccessQueries));
        Assert.That(userDirectory, Is.SameAs(channelDirectory));
    }
}
