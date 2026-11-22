using app.Domain.Common;
using app.Domain.Events;
using app.Infrastructure.Messaging;
using NUnit.Framework;

namespace app.Infrastructure.Tests;

[TestFixture]
public class DomainEventMapperTests
{
    private readonly Guid id = Guid.NewGuid();
    private readonly Guid otherId = Guid.NewGuid();
    private readonly DateTimeOffset now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    private sealed record UnsupportedDomainEvent(Guid ActorId, DateTimeOffset OccurredAt)
        : DomainEvent(ActorId, OccurredAt);

    [Test]
    public void Map_AllDomainEvents_ReturnsMatchingIntegrationEvents()
    {
        DomainEvent[] domainEvents =
        [
            new ServerCreated(id, otherId, "Server", now),
            new ChannelCreated(id, otherId, "general", otherId, now),
            new InviteCreated(id, otherId, otherId, "CODE123456", now, now.AddDays(7)),
            new MemberJoined(id, otherId, "CODE123456", now),
            new MemberLeft(id, otherId, now),
            new MessageCreated(id, otherId, otherId, otherId, "Hello", now, null, null, 1),
            new MessageEdited(id, otherId, otherId, otherId, "Edited", now, now, 2),
            new MessageDeleted(id, otherId, otherId, otherId, now, null, now, 2)
        ];

        foreach (var domainEvent in domainEvents)
        {
            var mapped = DomainEventMapper.Map(domainEvent);

            Assert.That(mapped, Is.Not.Null);
            Assert.That(mapped.GetType().Name, Is.EqualTo(domainEvent.GetType().Name));
            Assert.That(mapped.EventId, Is.EqualTo(domainEvent.EventId));
            Assert.That(mapped.EventVersion, Is.EqualTo(1));
            Assert.That(mapped.OccurredAt, Is.EqualTo(domainEvent.OccurredAt));
            Assert.That(mapped.ActorId, Is.EqualTo(domainEvent.ActorId));
        }

        var concreteDomainEventTypes = typeof(DomainEvent).Assembly
            .GetTypes()
            .Where(type => typeof(DomainEvent).IsAssignableFrom(type)
                && type is { IsAbstract: false, IsInterface: false })
            .Select(type => type.Name)
            .OrderBy(name => name)
            .ToArray();

        var coveredTypes = domainEvents
            .Select(domainEvent => domainEvent.GetType().Name)
            .OrderBy(name => name)
            .ToArray();

        Assert.That(concreteDomainEventTypes, Is.EqualTo(coveredTypes));
    }

    [Test]
    public void Map_WhenDomainEventIsUnsupported_ThrowsNotSupportedException()
    {
        var unsupported = new UnsupportedDomainEvent(otherId, now);

        Assert.That(
            () => DomainEventMapper.Map(unsupported),
            Throws.TypeOf<NotSupportedException>());
    }
}
