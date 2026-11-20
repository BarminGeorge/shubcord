using app.Application.Exceptions;
using app.Domain.Messages;
using app.Domain.Servers;
using app.Domain.UserProfiles;
using app.Infrastructure.Persistence;
using app.Infrastructure.Persistence.Repositories;
using FakeItEasy;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using Testcontainers.PostgreSql;

namespace app.Infrastructure.Tests;

[TestFixture]
[Category("Integration")]
public class PersistenceQueryTests
{
    private PostgreSqlContainer _container = null!;
    private string _connectionString = null!;

    private Guid _serverId;
    private Guid _channelId;
    private Guid _ownerId;
    private Guid _otherUserId;
    private Guid _messageId;

    private static readonly DateTimeOffset Now =
        new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [OneTimeSetUp]
    public async Task StartPostgresAsync()
    {
        _container = new PostgreSqlBuilder("postgres:16-alpine").Build();

        await _container.StartAsync();
        _connectionString = _container.GetConnectionString();

        await using var dbContext = CreateContext();
        await dbContext.Database.MigrateAsync();
    }

    [OneTimeTearDown]
    public async Task StopPostgresAsync()
    {
        await _container.DisposeAsync();
    }

    [SetUp]
    public async Task SeedAsync()
    {
        _serverId = Guid.NewGuid();
        _channelId = Guid.NewGuid();
        _ownerId = Guid.NewGuid();
        _otherUserId = Guid.NewGuid();
        _messageId = Guid.NewGuid();

        await using var dbContext = CreateContext();

        var owner = UserProfile.Create(_ownerId, "https://idp", $"owner-{_ownerId}", "Owner", Now);
        var other = UserProfile.Create(_otherUserId, "https://idp", $"other-{_otherUserId}", "Other", Now);
        var serverCreation = Server.Create(_serverId, _ownerId, "Server", _channelId, Now);
        var message = Message.Create(_messageId, _serverId, _channelId, _ownerId, "Hello", Now);

        dbContext.UserProfiles.AddRange(owner, other);
        dbContext.Servers.Add(serverCreation.Server);
        dbContext.ServerMembers.Add(serverCreation.OwnerMembership);
        dbContext.Channels.Add(serverCreation.DefaultChannel);
        dbContext.Messages.Add(message);

        await dbContext.SaveChangesAsync();
    }

    [Test]
    public async Task GetAccessAsync_WhenMember_ReturnsTrue()
    {
        await using var dbContext = CreateContext();
        var repository = new ChannelRepository(dbContext);

        var access = await repository.GetAccessAsync(
            _serverId,
            _channelId,
            _ownerId,
            CancellationToken.None);

        Assert.That(access, Is.Not.Null);
        Assert.That(access!.IsMember, Is.True);
    }

    [Test]
    public async Task GetAccessAsync_WhenNotMember_ReturnsFalse()
    {
        await using var dbContext = CreateContext();
        var repository = new ChannelRepository(dbContext);

        var access = await repository.GetAccessAsync(
            _serverId,
            _channelId,
            _otherUserId,
            CancellationToken.None);

        Assert.That(access, Is.Not.Null);
        Assert.That(access!.IsMember, Is.False);
    }

    [Test]
    public async Task GetAccessAsync_WhenChannelMissing_ReturnsNull()
    {
        await using var dbContext = CreateContext();
        var repository = new ChannelRepository(dbContext);

        var access = await repository.GetAccessAsync(
            _serverId,
            Guid.NewGuid(),
            _ownerId,
            CancellationToken.None);

        Assert.That(access, Is.Null);
    }

    [Test]
    public async Task GetForModificationAsync_WhenMember_ReturnsMessageAndMembership()
    {
        await using var dbContext = CreateContext();
        var repository = new MessageRepository(dbContext);

        var access = await repository.GetForModificationAsync(
            _serverId,
            _channelId,
            _messageId,
            _ownerId,
            CancellationToken.None);

        Assert.That(access, Is.Not.Null);
        Assert.That(access!.Message, Is.Not.Null);
        Assert.That(access.Membership, Is.Not.Null);
    }

    [Test]
    public async Task GetForModificationAsync_WhenNotMemberWithExistingMessage_ReturnsNullMembership()
    {
        await using var dbContext = CreateContext();
        var repository = new MessageRepository(dbContext);

        var access = await repository.GetForModificationAsync(
            _serverId,
            _channelId,
            _messageId,
            _otherUserId,
            CancellationToken.None);

        Assert.That(access, Is.Not.Null);
        Assert.That(access!.Message, Is.Not.Null);
        Assert.That(access.Membership, Is.Null);
    }

    [Test]
    public async Task GetForModificationAsync_WhenNotMemberAndMessageMissing_ReturnsNulls()
    {
        await using var dbContext = CreateContext();
        var repository = new MessageRepository(dbContext);

        var access = await repository.GetForModificationAsync(
            _serverId,
            _channelId,
            Guid.NewGuid(),
            _otherUserId,
            CancellationToken.None);

        Assert.That(access, Is.Not.Null);
        Assert.That(access!.Message, Is.Null);
        Assert.That(access.Membership, Is.Null);
    }

    [Test]
    public async Task GetWithMembershipAsync_WhenMember_ReturnsServerAndMembership()
    {
        await using var dbContext = CreateContext();
        var repository = new ServerRepository(dbContext);

        var access = await repository.GetWithMembershipAsync(
            _serverId,
            _ownerId,
            CancellationToken.None);

        Assert.That(access, Is.Not.Null);
        Assert.That(access!.Server.Id, Is.EqualTo(_serverId));
        Assert.That(access.Member, Is.Not.Null);
    }

    [Test]
    public async Task GetWithMembershipAsync_WhenServerMissing_ReturnsNull()
    {
        await using var dbContext = CreateContext();
        var repository = new ServerRepository(dbContext);

        var access = await repository.GetWithMembershipAsync(
            Guid.NewGuid(),
            _ownerId,
            CancellationToken.None);

        Assert.That(access, Is.Null);
    }

    [Test]
    public async Task SaveChangesAsync_PublishesDomainEventsAndClearsThem()
    {
        await using var dbContext = CreateContext();
        var publishEndpoint = A.Fake<IPublishEndpoint>();
        var unitOfWork = new UnitOfWork(dbContext, publishEndpoint);
        var serverId = Guid.NewGuid();
        var channelId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();

        var owner = UserProfile.Create(ownerId, "https://idp", $"owner-{ownerId}", "Owner", Now);
        var creation = Server.Create(serverId, ownerId, "Server", channelId, Now);

        dbContext.UserProfiles.Add(owner);
        dbContext.Servers.Add(creation.Server);
        dbContext.ServerMembers.Add(creation.OwnerMembership);
        dbContext.Channels.Add(creation.DefaultChannel);

        await unitOfWork.SaveChangesAsync(CancellationToken.None);

        A.CallTo(() => publishEndpoint.Publish(
                A<object>._,
                A<Type>._,
                A<CancellationToken>._))
            .MustHaveHappened(3, Times.Exactly);

        Assert.That(creation.Server.DomainEvents, Is.Empty);
        Assert.That(creation.OwnerMembership.DomainEvents, Is.Empty);
        Assert.That(creation.DefaultChannel.DomainEvents, Is.Empty);
    }

    [Test]
    public async Task SaveChangesAsync_WhenUniqueConstraintViolated_ThrowsMappedExceptionAndClearsChanges()
    {
        await using var dbContext = CreateContext();
        var publishEndpoint = A.Fake<IPublishEndpoint>();
        var unitOfWork = new UnitOfWork(dbContext, publishEndpoint);
        var issuer = $"issuer-{Guid.NewGuid()}";
        var subject = $"subject-{Guid.NewGuid()}";

        var first = UserProfile.Create(Guid.NewGuid(), issuer, subject, "First", Now);
        dbContext.UserProfiles.Add(first);
        await dbContext.SaveChangesAsync();

        var duplicate = UserProfile.Create(Guid.NewGuid(), issuer, subject, "Duplicate", Now);
        dbContext.UserProfiles.Add(duplicate);

        var exception = Assert.ThrowsAsync<UniqueConstraintViolationException>(
            async () => await unitOfWork.SaveChangesAsync(CancellationToken.None));

        Assert.That(exception, Is.Not.Null);
        Assert.That(exception!.Constraint, Is.EqualTo(PersistenceConstraint.UserProfileIdentity));
        Assert.That(dbContext.ChangeTracker.Entries(), Is.Empty);
    }

    private AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

        return new AppDbContext(options);
    }
}
