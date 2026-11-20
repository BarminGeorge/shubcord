using app.Domain.Common;
using app.Domain.Events;
using app.Infrastructure.Messaging;
using IntegrationEvents = app.Application.Contracts.Events;
using NUnit.Framework;

namespace app.Infrastructure.Tests;

[TestFixture]
public class DomainEventMapperTests
{
    private readonly Guid _id = Guid.NewGuid();
    private readonly Guid _otherId = Guid.NewGuid();
    private readonly DateTimeOffset _now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public void Map_AllDomainEvents_ReturnsMatchingIntegrationEvents()
    {
        DomainEvent[] domainEvents =
        [
            new ServerCreated(_id, _otherId, "Server", _now),
            new ChannelCreated(_id, _otherId, "general", _otherId, _now),
            new InviteCreated(_id, _otherId, _otherId, "CODE123456", _now, _now.AddDays(7)),
            new MemberJoined(_id, _otherId, "CODE123456", _now),
            new MemberLeft(_id, _otherId, _now),
            new MessageCreated(_id, _otherId, _otherId, _otherId, "Hello", _now),
            new MessageEdited(_id, _otherId, _otherId, _otherId, "Edited", _now, _now, 2),
            new MessageDeleted(_id, _otherId, _otherId, _otherId, _now, null, _now, 2)
        ];

        foreach (var domainEvent in domainEvents)
        {
            var mapped = DomainEventMapper.Map(domainEvent) as IntegrationEvents.IntegrationEvent;

            Assert.That(mapped, Is.Not.Null);
            Assert.That(mapped!.GetType().Name, Is.EqualTo(domainEvent.GetType().Name));
            Assert.That(mapped.EventId, Is.EqualTo(domainEvent.EventId));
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
}
