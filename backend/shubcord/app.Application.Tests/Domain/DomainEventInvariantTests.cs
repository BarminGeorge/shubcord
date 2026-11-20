using app.Domain.Channels;
using app.Domain.Common;
using app.Domain.Events;
using app.Domain.Invites;
using app.Domain.Messages;
using app.Domain.Servers;
using NUnit.Framework;

namespace app.Application.Tests.Domain;

[TestFixture]
public class DomainEventInvariantTests
{
    private readonly Guid _serverId = Guid.NewGuid();
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _channelId = Guid.NewGuid();
    private readonly DateTimeOffset _now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public void ServerCreated_UsesOwnerAsActorAndCreationAsOccurrence()
    {
        var server = Server.Create(_serverId, _userId, "Server", Guid.NewGuid(), _now).Server;
        var domainEvent = Single<ServerCreated>(server);

        Assert.That(domainEvent.ActorId, Is.EqualTo(domainEvent.OwnerId));
        Assert.That(domainEvent.OccurredAt, Is.EqualTo(domainEvent.CreatedAt));
    }

    [Test]
    public void ChannelCreated_UsesCreatorAsActorAndCreationAsOccurrence()
    {
        var channel = Channel.Create(_channelId, _serverId, "general", _userId, _now);
        var domainEvent = Single<ChannelCreated>(channel);

        Assert.That(domainEvent.ActorId, Is.EqualTo(domainEvent.CreatedBy));
        Assert.That(domainEvent.OccurredAt, Is.EqualTo(domainEvent.CreatedAt));
    }

    [Test]
    public void InviteCreated_UsesCreatorAsActorAndCreationAsOccurrence()
    {
        var invite = Invite.Create(Guid.NewGuid(), _serverId, _userId, "CODE123456", _now);
        var domainEvent = Single<InviteCreated>(invite);

        Assert.That(domainEvent.ActorId, Is.EqualTo(domainEvent.CreatedBy));
        Assert.That(domainEvent.OccurredAt, Is.EqualTo(domainEvent.CreatedAt));
    }

    [Test]
    public void MessageCreated_UsesAuthorAsActorAndCreationAsOccurrence()
    {
        var message = Message.Create(Guid.NewGuid(), _serverId, _channelId, _userId, "Hello", _now);
        var domainEvent = Single<MessageCreated>(message);

        Assert.That(domainEvent.ActorId, Is.EqualTo(domainEvent.AuthorId));
        Assert.That(domainEvent.OccurredAt, Is.EqualTo(domainEvent.CreatedAt));
    }

    [Test]
    public void MemberJoined_UsesUserAsActorAndJoinTimeAsOccurrence()
    {
        var member = ServerMember.Create(_serverId, _userId, _now);
        var domainEvent = Single<MemberJoined>(member);

        Assert.That(domainEvent.ActorId, Is.EqualTo(domainEvent.UserId));
        Assert.That(domainEvent.OccurredAt, Is.EqualTo(domainEvent.JoinedAt));
    }

    private static TEvent Single<TEvent>(Entity entity)
        where TEvent : DomainEvent =>
        entity.DomainEvents.OfType<TEvent>().Single();
}
