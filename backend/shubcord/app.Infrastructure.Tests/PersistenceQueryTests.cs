using System.Diagnostics.Metrics;
using System.Text.Json;
using app.Application.Errors;
using app.Application.Models;
using app.Application.Pagination;
using app.Domain.Channels;
using app.Domain.Invites;
using app.Domain.Messages;
using app.Domain.Servers;
using app.Domain.UserProfiles;
using app.Infrastructure.Messaging;
using app.Infrastructure.Observability;
using app.Infrastructure.Persistence;
using app.Infrastructure.Persistence.ReadModels;
using app.Infrastructure.Persistence.Repositories.Read;
using app.Infrastructure.Persistence.Repositories.Write;
using FakeItEasy;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using Testcontainers.PostgreSql;

namespace app.Infrastructure.Tests;

[TestFixture]
[Category("Integration")]
public class PersistenceQueryTests
{
    private PostgreSqlContainer container = null!;
    private string connectionString = null!;

    private Guid serverId;
    private Guid channelId;
    private Guid ownerId;
    private Guid otherUserId;
    private Guid messageId;

    private readonly DateTimeOffset now =
        new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [OneTimeSetUp]
    public async Task StartPostgresAsync()
    {
        container = new PostgreSqlBuilder("postgres:16-alpine").Build();

        await container.StartAsync();
        connectionString = container.GetConnectionString();

        await using var dbContext = CreateContext();
        await dbContext.Database.MigrateAsync();

        await using var readModelDbContext = CreateReadModelContext();
        await readModelDbContext.Database.MigrateAsync();
    }

    [OneTimeTearDown]
    public async Task StopPostgresAsync()
    {
        await container.DisposeAsync();
    }

    [SetUp]
    public async Task SeedAsync()
    {
        serverId = Guid.NewGuid();
        channelId = Guid.NewGuid();
        ownerId = Guid.NewGuid();
        otherUserId = Guid.NewGuid();
        messageId = Guid.NewGuid();

        await using var dbContext = CreateContext();

        var owner = UserProfile.Create(ownerId, "https://idp", $"owner-{ownerId}", "Owner", now);
        var other = UserProfile.Create(otherUserId, "https://idp", $"other-{otherUserId}", "Other", now);
        var serverCreation = ServerFactory.Create(serverId, ownerId, "Server", channelId, now);
        var message = Message.Create(messageId, serverId, channelId, ownerId, "Hello", now);

        dbContext.UserProfiles.AddRange(owner, other);
        dbContext.Servers.Add(serverCreation.Server);
        dbContext.ServerMembers.Add(serverCreation.OwnerMembership);
        dbContext.Channels.Add(serverCreation.DefaultChannel);
        dbContext.Messages.Add(message);

        await dbContext.SaveChangesAsync();
    }

    [Test]
    public async Task ChannelRepository_GetByIdAndAdd_PersistsAndLoadsChannel()
    {
        await using var dbContext = CreateContext();
        var repository = new ChannelRepository(dbContext);
        var newChannel = Channel.Create(Guid.NewGuid(), serverId, "announcements", ownerId, now);

        repository.Add(newChannel);
        await dbContext.SaveChangesAsync();

        var loaded = await repository.GetByIdAsync(serverId, newChannel.Id, CancellationToken.None);
        var missing = await repository.GetByIdAsync(serverId, Guid.NewGuid(), CancellationToken.None);

        Assert.That(loaded, Is.Not.Null);
        Assert.That(loaded!.Name, Is.EqualTo("announcements"));
        Assert.That(missing, Is.Null);
    }

    [Test]
    public async Task GetAccessAsync_WhenMember_ReturnsTrue()
    {
        await using var dbContext = CreateContext();
        var repository = new ChannelRepository(dbContext);

        var access = await repository.GetAccessAsync(
            serverId,
            channelId,
            ownerId,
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
            serverId,
            channelId,
            otherUserId,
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
            serverId,
            Guid.NewGuid(),
            ownerId,
            CancellationToken.None);

        Assert.That(access, Is.Null);
    }

    [Test]
    public async Task GetForModificationAsync_WhenChannelMissing_ReturnsNull()
    {
        await using var dbContext = CreateContext();
        var repository = new MessageRepository(dbContext);

        var access = await repository.GetForModificationAsync(
            serverId,
            Guid.NewGuid(),
            messageId,
            ownerId,
            CancellationToken.None);

        Assert.That(access, Is.Null);
    }

    [Test]
    public async Task GetForModificationAsync_WhenMember_ReturnsMessageAndMembership()
    {
        await using var dbContext = CreateContext();
        var repository = new MessageRepository(dbContext);

        var access = await repository.GetForModificationAsync(
            serverId,
            channelId,
            messageId,
            ownerId,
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
            serverId,
            channelId,
            messageId,
            otherUserId,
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
            serverId,
            channelId,
            Guid.NewGuid(),
            otherUserId,
            CancellationToken.None);

        Assert.That(access, Is.Not.Null);
        Assert.That(access!.Message, Is.Null);
        Assert.That(access.Membership, Is.Null);
    }

    [Test]
    public async Task ServerRepository_GetByIdAndAdd_PersistsAndLoadsServer()
    {
        await using var dbContext = CreateContext();
        var repository = new ServerRepository(dbContext);
        var newServer = Server.Create(Guid.NewGuid(), ownerId, "New Server", now);

        repository.Add(newServer);
        await dbContext.SaveChangesAsync();

        var loaded = await repository.GetByIdAsync(newServer.Id, CancellationToken.None);
        var missing = await repository.GetByIdAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.That(loaded, Is.Not.Null);
        Assert.That(loaded!.Name, Is.EqualTo("New Server"));
        Assert.That(missing, Is.Null);
    }

    [Test]
    public async Task GetWithMembershipAsync_WhenMember_ReturnsServerAndMembership()
    {
        await using var dbContext = CreateContext();
        var repository = new ServerRepository(dbContext);

        var access = await repository.GetWithMembershipAsync(
            serverId,
            ownerId,
            CancellationToken.None);

        Assert.That(access, Is.Not.Null);
        Assert.That(access!.Server.Id, Is.EqualTo(serverId));
        Assert.That(access.Member, Is.Not.Null);
    }

    [Test]
    public async Task GetWithMembershipAsync_WhenNotMember_ReturnsServerAndNullMembership()
    {
        await using var dbContext = CreateContext();
        var repository = new ServerRepository(dbContext);

        var access = await repository.GetWithMembershipAsync(
            serverId,
            otherUserId,
            CancellationToken.None);

        Assert.That(access, Is.Not.Null);
        Assert.That(access!.Server.Id, Is.EqualTo(serverId));
        Assert.That(access.Member, Is.Null);
    }

    [Test]
    public async Task GetWithMembershipAsync_WhenServerMissing_ReturnsNull()
    {
        await using var dbContext = CreateContext();
        var repository = new ServerRepository(dbContext);

        var access = await repository.GetWithMembershipAsync(
            Guid.NewGuid(),
            ownerId,
            CancellationToken.None);

        Assert.That(access, Is.Null);
    }

    [Test]
    public async Task ServerMemberRepository_AddGetAndRemove_ManagesMembership()
    {
        await using var dbContext = CreateContext();
        var repository = new ServerMemberRepository(dbContext);
        var member = ServerMember.Create(serverId, otherUserId, now);

        repository.Add(member);
        await dbContext.SaveChangesAsync();
        dbContext.ChangeTracker.Clear();

        var loaded = await repository.GetAsync(serverId, otherUserId, CancellationToken.None);
        Assert.That(loaded, Is.Not.Null);

        repository.Remove(loaded!);
        await dbContext.SaveChangesAsync();

        var afterRemove = await repository.GetAsync(serverId, otherUserId, CancellationToken.None);
        Assert.That(afterRemove, Is.Null);
    }

    [Test]
    public async Task ServerMemberReadRepository_ReturnsOwnerFlagServerIdsAndStableOrder()
    {
        await using var dbContext = CreateContext();
        dbContext.ServerMembers.Add(ServerMember.Create(serverId, otherUserId, now.AddMinutes(1)));
        await dbContext.SaveChangesAsync();

        var repository = new ServerMemberReadRepository(dbContext);

        var members = await repository.GetByServerIdAsync(serverId, CancellationToken.None);
        var serverIds = await repository.GetServerIdsAsync(ownerId, CancellationToken.None);

        Assert.That(members, Has.Count.EqualTo(2));
        Assert.That(members[0].UserId, Is.EqualTo(ownerId));
        Assert.That(members[0].DisplayName, Is.EqualTo("Owner"));
        Assert.That(members[0].IsOwner, Is.True);
        Assert.That(members[1].UserId, Is.EqualTo(otherUserId));
        Assert.That(members[1].IsOwner, Is.False);
        Assert.That(serverIds, Is.EqualTo(new[] { serverId }));
    }

    [Test]
    public async Task UserServerReadRepository_ReturnsUserServers()
    {
        await using var dbContext = CreateContext();
        var repository = new UserServerReadRepository(dbContext);

        var servers = await repository.GetByUserIdAsync(ownerId, CancellationToken.None);

        Assert.That(servers, Has.Count.EqualTo(1));
        Assert.That(servers[0].Id, Is.EqualTo(serverId));
        Assert.That(servers[0].Name, Is.EqualTo("Server"));
    }

    [Test]
    public async Task ServerInviteReadRepository_ReturnsNewestInvitesFirst()
    {
        await using var dbContext = CreateContext();
        var older = Invite.Create(Guid.NewGuid(), serverId, ownerId, "OLDERCODE1", now.AddMinutes(-2));
        var newer = Invite.Create(Guid.NewGuid(), serverId, ownerId, "NEWERCODE1", now.AddMinutes(-1));
        dbContext.Invites.AddRange(older, newer);
        await dbContext.SaveChangesAsync();

        var repository = new ServerInviteReadRepository(dbContext);
        var invites = await repository.GetByServerIdAsync(serverId, CancellationToken.None);

        Assert.That(invites, Has.Count.EqualTo(2));
        Assert.That(invites[0].Id, Is.EqualTo(newer.Id));
        Assert.That(invites[0].CreatorDisplayName, Is.EqualTo("Owner"));
    }

    [Test]
    public async Task ServerChannelReadRepository_ReturnsChannelsWithCountersAndHandlesEmptyInputs()
    {
        await using var dbContext = CreateContext();
        await using var readModelDbContext = CreateReadModelContext();

        readModelDbContext.ChannelMessageCounters.Add(new ChannelMessageCounter
        {
            ChannelId = channelId,
            ServerId = serverId,
            TotalCount = 5,
            ActiveCount = 4
        });
        await readModelDbContext.SaveChangesAsync();

        var repository = new ServerChannelReadRepository(dbContext, readModelDbContext);
        var channels = await repository.GetByServerIdAsync(serverId, CancellationToken.None);
        var emptyIds = await repository.GetByServerIdsAsync([], CancellationToken.None);
        var missingServer = await repository.GetByServerIdsAsync([Guid.NewGuid()], CancellationToken.None);

        Assert.That(channels, Has.Count.EqualTo(1));
        Assert.That(channels[0].Id, Is.EqualTo(channelId));
        Assert.That(channels[0].TotalCount, Is.EqualTo(5));
        Assert.That(channels[0].ActiveCount, Is.EqualTo(4));
        Assert.That(emptyIds, Is.Empty);
        Assert.That(missingServer, Is.Empty);
    }

    [Test]
    public async Task ServerJournalReadRepository_ReturnsEventsNewestFirstAndHandlesPayloads()
    {
        await using var readModelDbContext = CreateReadModelContext();
        var logger = NullLogger<ServerJournalReadRepository>.Instance;

        readModelDbContext.ServerEvents.AddRange(
            new ServerEvent
            {
                EventId = Guid.NewGuid(),
                ServerId = serverId,
                OccurredAt = now.AddMinutes(-3),
                Type = ServerEventType.MemberLeft,
                ActorId = ownerId,
                ActorDisplayName = "Owner",
                Payload = "{}"
            },
            new ServerEvent
            {
                EventId = Guid.NewGuid(),
                ServerId = serverId,
                OccurredAt = now.AddMinutes(-2),
                Type = ServerEventType.ServerCreated,
                ActorId = ownerId,
                ActorDisplayName = "Owner",
                Payload = "{}"
            },
            new ServerEvent
            {
                EventId = Guid.NewGuid(),
                ServerId = serverId,
                OccurredAt = now.AddMinutes(-1),
                Type = ServerEventType.ChannelCreated,
                ActorId = ownerId,
                ActorDisplayName = "Owner",
                ChannelName = "general",
                Payload = """{"value":2}"""
            });
        await readModelDbContext.SaveChangesAsync();

        var repository = new ServerJournalReadRepository(readModelDbContext, logger);
        var journal = await repository.GetByServerIdAsync(
            serverId,
            new CursorPageQuery(null, 100, CancellationToken.None));

        Assert.That(journal, Has.Count.EqualTo(3));
        Assert.That(journal[0].Type, Is.EqualTo(ServerEventType.ChannelCreated));
        Assert.That(journal[0].ActorDisplayName, Is.EqualTo("Owner"));
        Assert.That(journal[0].ChannelName, Is.EqualTo("general"));
        Assert.That(journal[0].Payload?.GetProperty("value").GetInt32(), Is.EqualTo(2));
        Assert.That(journal[1].Type, Is.EqualTo(ServerEventType.ServerCreated));
        Assert.That(journal[1].Payload?.ValueKind, Is.EqualTo(JsonValueKind.Object));
        Assert.That(journal[2].Type, Is.EqualTo(ServerEventType.MemberLeft));
        Assert.That(journal[2].Payload?.ValueKind, Is.EqualTo(JsonValueKind.Object));
    }

    [Test]
    public async Task SaveChangesAsync_PublishesDomainEventsAndClearsThem()
    {
        await using var dbContext = CreateContext();
        var publishEndpoint = A.Fake<IPublishEndpoint>();
        var unitOfWork = new UnitOfWork(dbContext, new DomainEventPublisher(publishEndpoint, new IntegrationEventEnricher(dbContext)));
        var newServerId = Guid.NewGuid();
        var newChannelId = Guid.NewGuid();
        var newOwnerId = Guid.NewGuid();

        var owner = UserProfile.Create(newOwnerId, "https://idp", $"owner-{newOwnerId}", "Owner", now);
        var creation = ServerFactory.Create(newServerId, newOwnerId, "Server", newChannelId, now);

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
    public async Task SaveChangesAsync_AfterCommit_RecordsBusinessMetrics()
    {
        var measurements = new List<(string Instrument, long Value, Dictionary<string, object?> Tags)>();
        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, meterListener) =>
            {
                if (instrument.Meter.Name == BusinessMetrics.MeterName)
                    meterListener.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
        {
            var tagValues = new Dictionary<string, object?>();
            foreach (var tag in tags)
                tagValues[tag.Key] = tag.Value;
            measurements.Add((instrument.Name, value, tagValues));
        });
        listener.Start();

        await using var dbContext = CreateContext();
        var publishEndpoint = A.Fake<IPublishEndpoint>();
        var unitOfWork = new UnitOfWork(dbContext, new DomainEventPublisher(publishEndpoint, new IntegrationEventEnricher(dbContext)));
        var newServerId = Guid.NewGuid();
        var newOwnerId = Guid.NewGuid();

        var owner = UserProfile.Create(newOwnerId, "https://idp", $"owner-{newOwnerId}", "Owner", now);
        var creation = ServerFactory.Create(newServerId, newOwnerId, "Metrics server", Guid.NewGuid(), now);

        dbContext.UserProfiles.Add(owner);
        dbContext.Servers.Add(creation.Server);
        dbContext.ServerMembers.Add(creation.OwnerMembership);
        dbContext.Channels.Add(creation.DefaultChannel);

        var result = await unitOfWork.SaveChangesAsync(CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(measurements.Any(measurement =>
            measurement.Instrument == "shubcord.business.events" &&
            Equals(measurement.Tags["event"], "server.created")), Is.True);
        Assert.That(measurements.Any(measurement =>
            measurement.Instrument == "shubcord.business.events" &&
            Equals(measurement.Tags["event"], "channel.created")), Is.True);
    }

    [Test]
    public async Task SaveChangesAsync_WhenUniqueConstraintViolated_ReturnsMappedConflictAndClearsChanges()
    {
        await using var dbContext = CreateContext();
        var publishEndpoint = A.Fake<IPublishEndpoint>();
        var unitOfWork = new UnitOfWork(dbContext, new DomainEventPublisher(publishEndpoint, new IntegrationEventEnricher(dbContext)));
        var issuer = $"issuer-{Guid.NewGuid()}";
        var subject = $"subject-{Guid.NewGuid()}";

        var first = UserProfile.Create(Guid.NewGuid(), issuer, subject, "First", now);
        dbContext.UserProfiles.Add(first);
        await dbContext.SaveChangesAsync();

        var duplicate = UserProfile.Create(Guid.NewGuid(), issuer, subject, "Duplicate", now);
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
        var unitOfWork = new UnitOfWork(dbContext, new DomainEventPublisher(publishEndpoint, new IntegrationEventEnricher(dbContext)));

        var first = Invite.Create(Guid.NewGuid(), serverId, ownerId, "DUPCODE123", now);
        dbContext.Invites.Add(first);
        await unitOfWork.SaveChangesAsync(CancellationToken.None);

        var duplicate = Invite.Create(Guid.NewGuid(), serverId, ownerId, "DUPCODE123", now);
        dbContext.Invites.Add(duplicate);

        var result = await unitOfWork.SaveChangesAsync(CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(duplicate.DomainEvents, Is.Empty);
        Assert.That(dbContext.ChangeTracker.Entries(), Is.Empty);
    }

    [Test]
    public async Task SaveChangesAsync_WhenForeignKeyViolated_RethrowsAndClearsDomainEvents()
    {
        await using var dbContext = CreateContext();
        var publishEndpoint = A.Fake<IPublishEndpoint>();
        var unitOfWork = new UnitOfWork(dbContext, new DomainEventPublisher(publishEndpoint, new IntegrationEventEnricher(dbContext)));
        var invalidChannel = Channel.Create(Guid.NewGuid(), Guid.NewGuid(), "orphan", ownerId, now);

        dbContext.Channels.Add(invalidChannel);

        Assert.ThrowsAsync<DbUpdateException>(() =>
            unitOfWork.SaveChangesAsync(CancellationToken.None));
        Assert.That(invalidChannel.DomainEvents, Is.Empty);
    }

    [Test]
    public async Task ChannelMessageReadRepository_ReturnsCursorPagedHistoryWithAuthorDisplayName()
    {
        await using var dbContext = CreateContext();
        var secondMessageId = Guid.NewGuid();
        var secondMessage = Message.Create(
            secondMessageId,
            serverId,
            channelId,
            ownerId,
            "Second",
            now.AddMinutes(1));
        dbContext.Messages.Add(secondMessage);
        await dbContext.SaveChangesAsync();

        var repository = new ChannelMessageReadRepository(dbContext);

        var firstPage = await repository.GetHistoryAsync(
            serverId,
            channelId,
            new CursorPageQuery(null, 1, CancellationToken.None));

        Assert.That(firstPage, Has.Count.EqualTo(1));
        Assert.That(firstPage[0].Id, Is.EqualTo(secondMessageId));
        Assert.That(firstPage[0].AuthorDisplayName, Is.EqualTo("Owner"));

        var secondPage = await repository.GetHistoryAsync(
            serverId,
            channelId,
            new CursorPageQuery((firstPage[0].CreatedAt, firstPage[0].Id), 10, CancellationToken.None));

        Assert.That(secondPage, Has.Count.EqualTo(1));
        Assert.That(secondPage[0].Id, Is.EqualTo(messageId));
    }

    [Test]
    public async Task MessageRepository_AddAndUpdateDetachedEntity_PersistsChanges()
    {
        await using var dbContext = CreateContext();
        var repository = new MessageRepository(dbContext);
        var newMessage = Message.Create(Guid.NewGuid(), serverId, channelId, ownerId, "Detached", now);

        repository.Add(newMessage);
        await dbContext.SaveChangesAsync();
        dbContext.ChangeTracker.Clear();

        newMessage.Edit(1, "Detached Updated", now.AddMinutes(1));
        repository.Update(newMessage, expectedRevision: 1);
        await dbContext.SaveChangesAsync();

        var reloaded = await dbContext.Messages.AsNoTracking().SingleAsync(m => m.Id == newMessage.Id);
        Assert.That(reloaded.Body, Is.EqualTo("Detached Updated"));
        Assert.That(reloaded.Revision, Is.EqualTo(2));
    }

    [Test]
    public async Task MessageRepository_Update_WhenRevisionStale_ReturnsConcurrencyConflictError()
    {
        await using var dbContext = CreateContext();
        var publishEndpoint = A.Fake<IPublishEndpoint>();
        var unitOfWork = new UnitOfWork(dbContext, new DomainEventPublisher(publishEndpoint, new IntegrationEventEnricher(dbContext)));
        var repository = new MessageRepository(dbContext);

        var access = await repository.GetForModificationAsync(
            serverId,
            channelId,
            messageId,
            ownerId,
            CancellationToken.None);

        Assert.That(access?.Message, Is.Not.Null);
        var message = access!.Message!;
        var editResult = message.Edit(message.Revision, "Updated", now.AddMinutes(1));
        Assert.That(editResult.IsSuccess, Is.True);

        repository.Update(message, expectedRevision: message.Revision + 10);

        var saveResult = await unitOfWork.SaveChangesAsync(CancellationToken.None);

        Assert.That(saveResult.IsFailed, Is.True);
        Assert.That(saveResult.Errors.OfType<ConcurrencyConflictError>(), Is.Not.Empty);
        Assert.That(message.DomainEvents, Is.Empty);
        Assert.That(dbContext.ChangeTracker.Entries(), Is.Empty);
    }

    [Test]
    public async Task UserProfileAndInviteRepositories_ReturnAndPersistExpectedEntities()
    {
        await using var dbContext = CreateContext();
        var inviteRepository = new InviteRepository(dbContext);
        var profileWriteRepository = new UserProfileRepository(dbContext);
        var profileReadRepository = new UserProfileReadRepository(dbContext);

        var newProfile = UserProfile.Create(Guid.NewGuid(), "https://idp", $"user-{Guid.NewGuid()}", "Initial", now);
        profileWriteRepository.Add(newProfile);

        var invite = Invite.Create(Guid.NewGuid(), serverId, ownerId, "LOOKUPCODE", now);
        inviteRepository.Add(invite);
        await dbContext.SaveChangesAsync();

        var trackedProfile = await profileWriteRepository.GetByIdentityAsync(
            newProfile.Issuer,
            newProfile.Subject,
            CancellationToken.None);
        var profileById = await profileReadRepository.GetByIdAsync(ownerId, CancellationToken.None);
        var profileByIdentity = await profileReadRepository.GetByIdentityAsync(
            "https://idp",
            $"owner-{ownerId}",
            CancellationToken.None);
        var loadedInvite = await inviteRepository.GetByCodeAsync("LOOKUPCODE", CancellationToken.None);

        Assert.That(trackedProfile?.Id, Is.EqualTo(newProfile.Id));
        Assert.That(profileById, Is.Not.Null);
        Assert.That(profileByIdentity?.Id, Is.EqualTo(ownerId));
        Assert.That(loadedInvite?.Id, Is.EqualTo(invite.Id));
    }

    [Test]
    public async Task ReadModelMigrationHostedService_WhenDevelopment_MigratesBothContexts()
    {
        var services = new ServiceCollection();
        services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));
        services.AddDbContext<ReadModelDbContext>(options =>
            ReadModelDbContext.ConfigureNpgsql(options, connectionString));

        await using var provider = services.BuildServiceProvider();
        var environment = A.Fake<IHostEnvironment>();
        var logger = NullLogger<ReadModelMigrationHostedService>.Instance;
        A.CallTo(() => environment.EnvironmentName).Returns(Environments.Development);

        var hostedService = new ReadModelMigrationHostedService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            environment,
            logger);

        await hostedService.StartAsync(CancellationToken.None);
    }

    private AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        return new AppDbContext(options);
    }

    private ReadModelDbContext CreateReadModelContext()
    {
        var optionsBuilder = new DbContextOptionsBuilder<ReadModelDbContext>();
        ReadModelDbContext.ConfigureNpgsql(optionsBuilder, connectionString);

        return new ReadModelDbContext(optionsBuilder.Options);
    }
}
