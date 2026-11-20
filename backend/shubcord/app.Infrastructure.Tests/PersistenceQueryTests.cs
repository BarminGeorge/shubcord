using app.Application.Errors;
using app.Application.Models;
using app.Application.Pagination;
using app.Domain.Invites;
using app.Domain.Messages;
using app.Domain.Servers;
using app.Domain.UserProfiles;
using app.Infrastructure.Persistence;
using app.Infrastructure.Persistence.ReadModels;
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

        await using var readModelDbContext = CreateReadModelContext();
        await readModelDbContext.Database.MigrateAsync();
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
        var serverCreation = ServerFactory.Create(_serverId, _ownerId, "Server", _channelId, Now);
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
    public async Task ServerMemberReadRepository_ReturnsOwnerFlagAndStableOrder()
    {
        await using var dbContext = CreateContext();
        var repository = new ServerMemberReadRepository(dbContext);

        var members = await repository.GetByServerIdAsync(_serverId, CancellationToken.None);

        Assert.That(members, Has.Count.EqualTo(1));
        Assert.That(members[0].UserId, Is.EqualTo(_ownerId));
        Assert.That(members[0].DisplayName, Is.EqualTo("Owner"));
        Assert.That(members[0].IsOwner, Is.True);
    }

    [Test]
    public async Task UserServerReadRepository_ReturnsUserServers()
    {
        await using var dbContext = CreateContext();
        var repository = new UserServerReadRepository(dbContext);

        var servers = await repository.GetByUserIdAsync(_ownerId, CancellationToken.None);

        Assert.That(servers, Has.Count.EqualTo(1));
        Assert.That(servers[0].Id, Is.EqualTo(_serverId));
        Assert.That(servers[0].Name, Is.EqualTo("Server"));
    }

    [Test]
    public async Task ServerInviteReadRepository_ReturnsNewestInvitesFirst()
    {
        await using var dbContext = CreateContext();
        var older = Invite.Create(Guid.NewGuid(), _serverId, _ownerId, "OLDERCODE1", Now.AddMinutes(-2));
        var newer = Invite.Create(Guid.NewGuid(), _serverId, _ownerId, "NEWERCODE1", Now.AddMinutes(-1));
        dbContext.Invites.AddRange(older, newer);
        await dbContext.SaveChangesAsync();

        var repository = new ServerInviteReadRepository(dbContext);
        var invites = await repository.GetByServerIdAsync(_serverId, CancellationToken.None);

        Assert.That(invites, Has.Count.EqualTo(2));
        Assert.That(invites[0].Id, Is.EqualTo(newer.Id));
        Assert.That(invites[0].CreatorDisplayName, Is.EqualTo("Owner"));
    }

    [Test]
    public async Task ServerChannelReadRepository_ReturnsChannelsWithCounters()
    {
        await using var dbContext = CreateContext();
        await using var readModelDbContext = CreateReadModelContext();

        readModelDbContext.ChannelMessageCounters.Add(new ChannelMessageCounter
        {
            ChannelId = _channelId,
            ServerId = _serverId,
            TotalCount = 5,
            ActiveCount = 4
        });
        await readModelDbContext.SaveChangesAsync();

        var repository = new ServerChannelReadRepository(dbContext, readModelDbContext);
        var channels = await repository.GetByServerIdsAsync([_serverId], CancellationToken.None);

        Assert.That(channels, Has.Count.EqualTo(1));
        Assert.That(channels[0].Id, Is.EqualTo(_channelId));
        Assert.That(channels[0].TotalCount, Is.EqualTo(5));
        Assert.That(channels[0].ActiveCount, Is.EqualTo(4));
    }

    [Test]
    public async Task ServerJournalReadRepository_ReturnsEventsNewestFirstAndParsesPayload()
    {
        await using var readModelDbContext = CreateReadModelContext();

        readModelDbContext.ServerEvents.AddRange(
            new ServerEvent
            {
                EventId = Guid.NewGuid(),
                ServerId = _serverId,
                OccurredAt = Now.AddMinutes(-2),
                Type = ServerEventType.ServerCreated,
                ActorId = _ownerId,
                ActorDisplayName = "Owner",
                Payload = """{"value":1}"""
            },
            new ServerEvent
            {
                EventId = Guid.NewGuid(),
                ServerId = _serverId,
                OccurredAt = Now.AddMinutes(-1),
                Type = ServerEventType.ChannelCreated,
                ActorId = _ownerId,
                ActorDisplayName = "Owner",
                ChannelName = "general",
                Payload = """{"value":2}"""
            });
        await readModelDbContext.SaveChangesAsync();

        var repository = new ServerJournalReadRepository(readModelDbContext);
        var journal = await repository.GetByServerIdAsync(
            _serverId,
            new CursorPageQuery(null, 100, CancellationToken.None));

        Assert.That(journal, Has.Count.EqualTo(2));
        Assert.That(journal[0].Type, Is.EqualTo(ServerEventType.ChannelCreated));
        Assert.That(journal[1].Type, Is.EqualTo(ServerEventType.ServerCreated));
        Assert.That(journal[0].ActorDisplayName, Is.EqualTo("Owner"));
        Assert.That(journal[0].ChannelName, Is.EqualTo("general"));
        Assert.That(journal[0].Payload?.GetProperty("value").GetInt32(), Is.EqualTo(2));
    }

    [Test]
    public async Task SaveChangesAsync_PublishesDomainEventsAndClearsThem()
    {
        await using var dbContext = CreateContext();
        var publishEndpoint = A.Fake<IPublishEndpoint>();
        var unitOfWork = new UnitOfWork(dbContext, new DomainEventPublisher(publishEndpoint));
        var serverId = Guid.NewGuid();
        var channelId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();

        var owner = UserProfile.Create(ownerId, "https://idp", $"owner-{ownerId}", "Owner", Now);
        var creation = ServerFactory.Create(serverId, ownerId, "Server", channelId, Now);

        dbContext.UserProfiles.Add(owner);
        dbContext.Servers.Add(creation.Server);
        dbContext.ServerMembers.Add(creation.OwnerMembership);
        dbContext.Channels.Add(creation.DefaultChannel);

        var result = await unitOfWork.SaveChangesAsync(CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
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
    public async Task SaveChangesAsync_WhenUniqueConstraintViolated_ReturnsMappedConflictAndClearsChanges()
    {
        await using var dbContext = CreateContext();
        var publishEndpoint = A.Fake<IPublishEndpoint>();
        var unitOfWork = new UnitOfWork(dbContext, new DomainEventPublisher(publishEndpoint));
        var issuer = $"issuer-{Guid.NewGuid()}";
        var subject = $"subject-{Guid.NewGuid()}";

        var first = UserProfile.Create(Guid.NewGuid(), issuer, subject, "First", Now);
        dbContext.UserProfiles.Add(first);
        await dbContext.SaveChangesAsync();

        var duplicate = UserProfile.Create(Guid.NewGuid(), issuer, subject, "Duplicate", Now);
        dbContext.UserProfiles.Add(duplicate);

        var result = await unitOfWork.SaveChangesAsync(CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(
            result.Errors.OfType<PersistenceConflictError>().Single().Constraint,
            Is.EqualTo(PersistenceConstraint.UserProfileIdentity));
        Assert.That(dbContext.ChangeTracker.Entries(), Is.Empty);
    }

    [Test]
    public async Task SaveChangesAsync_WhenUniqueConstraintViolated_ClearsDomainEvents()
    {
        await using var dbContext = CreateContext();
        var publishEndpoint = A.Fake<IPublishEndpoint>();
        var unitOfWork = new UnitOfWork(dbContext, new DomainEventPublisher(publishEndpoint));

        var first = Invite.Create(Guid.NewGuid(), _serverId, _ownerId, "DUPCODE123", Now);
        dbContext.Invites.Add(first);
        await unitOfWork.SaveChangesAsync(CancellationToken.None);

        var duplicate = Invite.Create(Guid.NewGuid(), _serverId, _ownerId, "DUPCODE123", Now);
        dbContext.Invites.Add(duplicate);

        var result = await unitOfWork.SaveChangesAsync(CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(duplicate.DomainEvents, Is.Empty);
        Assert.That(dbContext.ChangeTracker.Entries(), Is.Empty);
    }

    private AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

        return new AppDbContext(options);
    }

    private ReadModelDbContext CreateReadModelContext()
    {
        var options = new DbContextOptionsBuilder<ReadModelDbContext>()
            .UseNpgsql(
                _connectionString,
                npgsql =>
                {
                    npgsql.MapEnum<ServerEventType>("server_event_type", "read_model");
                    npgsql.MigrationsHistoryTable("__ef_migrations_history", "read_model");
                })
            .Options;

        return new ReadModelDbContext(options);
    }
}
