using app.Application.Contracts.Events;
using NUnit.Framework;

namespace app.Infrastructure.Tests;

[TestFixture]
public class MessagingTopologyTests
{
    [Test]
    public void Events_CoverAllIntegrationEventTypes()
    {
        var concreteTypes = typeof(IntegrationEvent).Assembly
            .GetTypes()
            .Where(type => typeof(IntegrationEvent).IsAssignableFrom(type)
                && type is { IsAbstract: false, IsInterface: false })
            .Select(type => type.Name)
            .OrderBy(name => name)
            .ToArray();

        var mappedTypes = MessagingTopology.Events
            .Select(binding => binding.MessageType.Name)
            .OrderBy(name => name)
            .ToArray();

        Assert.That(mappedTypes, Is.EqualTo(concreteTypes));
    }

    [Test]
    public void Events_HaveUniqueExchangeNames()
    {
        var exchangeNames = MessagingTopology.Events
            .Select(binding => binding.ExchangeName)
            .ToArray();

        Assert.That(exchangeNames, Is.Unique);
    }

    [Test]
    public void Events_BindDocumentedQueues()
    {
        var workerEvents = MessagingTopology.Events
            .Where(binding => binding.Worker)
            .Select(binding => binding.MessageType)
            .ToArray();

        var realtimeEvents = MessagingTopology.Events
            .Where(binding => binding.Realtime)
            .Select(binding => binding.MessageType)
            .ToArray();

        Assert.That(workerEvents, Is.EquivalentTo(MessagingTopology.Events.Select(binding => binding.MessageType)));
        Assert.That(
            realtimeEvents,
            Is.EquivalentTo(new[]
            {
                typeof(ChannelCreated),
                typeof(MemberJoined),
                typeof(MemberLeft),
                typeof(MessageCreated),
                typeof(MessageEdited),
                typeof(MessageDeleted)
            }));
    }
}
