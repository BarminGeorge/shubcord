using app.Domain.Channels;
using app.Domain.Common;
using app.Domain.Events;
using app.Domain.Invites;
using app.Domain.Messages;
using app.Domain.Servers;
using app.Domain.UserProfiles;
using NUnit.Framework;

namespace app.Application.Tests.Domain;

[TestFixture]
public class DomainEventInvariantTests
{
    private readonly Guid serverId = Guid.NewGuid();
    private readonly Guid userId = Guid.NewGuid();
    private readonly Guid channelId = Guid.NewGuid();
    private readonly DateTimeOffset now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public void ServerCreated_UsesOwnerAsActorAndCreationAsOccurrence()
    {
        var server = Server.Create(serverId, userId, "Server", now);
        var domainEvent = Single<ServerCreated>(server);

        Assert.That(domainEvent.EventId, Is.Not.EqualTo(Guid.Empty));
        Assert.That(domainEvent.ActorId, Is.EqualTo(userId));
        Assert.That(domainEvent.OccurredAt, Is.EqualTo(domainEvent.CreatedAt));
    }

    [Test]
    public void ChannelCreated_UsesCreatorAsActorAndCreationAsOccurrence()
    {
        var channel = Channel.Create(channelId, serverId, "general", userId, now);
        var domainEvent = Single<ChannelCreated>(channel);

        Assert.That(domainEvent.EventId, Is.Not.EqualTo(Guid.Empty));
        Assert.That(domainEvent.ActorId, Is.EqualTo(userId));
        Assert.That(domainEvent.OccurredAt, Is.EqualTo(domainEvent.CreatedAt));
    }

    [Test]
    public void InviteCreated_UsesCreatorAsActorAndCreationAsOccurrence()
    {
        var invite = Invite.Create(Guid.NewGuid(), serverId, userId, "CODE123456", now);
        var domainEvent = Single<InviteCreated>(invite);

        Assert.That(domainEvent.EventId, Is.Not.EqualTo(Guid.Empty));
        Assert.That(domainEvent.ActorId, Is.EqualTo(userId));
        Assert.That(domainEvent.OccurredAt, Is.EqualTo(domainEvent.CreatedAt));
    }

    [Test]
    public void MessageEvents_UseAuthorAsActorAndActionTimestampAsOccurrence()
    {
        var message = Message.Create(Guid.NewGuid(), serverId, channelId, userId, "Hello", now);
        var created = Single<MessageCreated>(message);

        Assert.That(created.ActorId, Is.EqualTo(userId));
        Assert.That(created.OccurredAt, Is.EqualTo(created.CreatedAt));

        var editedAt = now.AddMinutes(1);
        message.Edit(1, "Edited", editedAt);
        var edited = message.DomainEvents.OfType<MessageEdited>().Single();

        Assert.That(edited.ActorId, Is.EqualTo(userId));
        Assert.That(edited.OccurredAt, Is.EqualTo(editedAt));

        var deletedAt = now.AddMinutes(2);
        message.Delete(2, deletedAt);
        var deleted = message.DomainEvents.OfType<MessageDeleted>().Single();

        Assert.That(deleted.ActorId, Is.EqualTo(userId));
        Assert.That(deleted.OccurredAt, Is.EqualTo(deletedAt));
    }

    [Test]
    public void MemberJoinedAndLeft_UseUserAsActorAndActionTimestampAsOccurrence()
    {
        var server = Server.Create(serverId, Guid.NewGuid(), "Server", now);
        var member = ServerMember.Create(serverId, userId, "INVITE1234", now);
        var joined = Single<MemberJoined>(member);

        Assert.That(joined.ActorId, Is.EqualTo(userId));
        Assert.That(joined.InviteCode, Is.EqualTo("INVITE1234"));
        Assert.That(joined.OccurredAt, Is.EqualTo(joined.JoinedAt));

        var leftAt = now.AddMinutes(5);
        member.Leave(server, leftAt);
        var left = member.DomainEvents.OfType<MemberLeft>().Single();

        Assert.That(left.ActorId, Is.EqualTo(userId));
        Assert.That(left.OccurredAt, Is.EqualTo(leftAt));
    }

    [Test]
    public void ServerFactory_Create_BuildsServerOwnerMembershipAndDefaultChannel()
    {
        var creation = ServerFactory.Create(serverId, userId, "My Server", channelId, now);

        Assert.That(creation.Server.Id, Is.EqualTo(serverId));
        Assert.That(creation.Server.OwnerId, Is.EqualTo(userId));
        Assert.That(creation.Server.Name, Is.EqualTo("My Server"));
        Assert.That(creation.OwnerMembership.ServerId, Is.EqualTo(serverId));
        Assert.That(creation.OwnerMembership.UserId, Is.EqualTo(userId));
        Assert.That(creation.DefaultChannel.Id, Is.EqualTo(channelId));
        Assert.That(creation.DefaultChannel.Name, Is.EqualTo(Server.DefaultChannelName));
    }

    [Test]
    public void UserProfile_CreateAndUpdateDisplayName_NormalizesAndUpdatesName()
    {
        var defaultProfile = UserProfile.Create(userId, "https://idp", "sub-1", "   ", now);
        var namedProfile = UserProfile.Create(userId, "https://idp", "sub-2", "  Alice  ", now);

        namedProfile.UpdateDisplayName("Bob");

        Assert.That(defaultProfile.DisplayName, Is.EqualTo(UserProfile.DefaultDisplayName));
        Assert.That(namedProfile.DisplayName, Is.EqualTo("Bob"));
    }

    private static TEvent Single<TEvent>(Entity entity)
        where TEvent : DomainEvent =>
        entity.DomainEvents.OfType<TEvent>().Single();
}
