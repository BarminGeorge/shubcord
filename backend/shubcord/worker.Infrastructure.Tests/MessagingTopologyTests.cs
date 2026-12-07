using app.Application.Contracts.Events;

namespace worker.Infrastructure.Tests;

[TestFixture]
public class MessagingTopologyTests
{
    [Test]
    public void WorkerConsumesEveryIntegrationEvent()
    {
        var expected = typeof(IntegrationEvent).Assembly
            .GetTypes()
            .Where(type => typeof(IntegrationEvent).IsAssignableFrom(type)
                && type is { IsAbstract: false, IsInterface: false })
            .OrderBy(type => type.Name)
            .ToArray();
        var workerEvents = MessagingTopology.Events
            .Where(binding => binding.Worker)
            .Select(binding => binding.MessageType)
            .OrderBy(type => type.Name)
            .ToArray();

        Assert.That(workerEvents, Is.EqualTo(expected));
    }

    [Test]
    public void WorkerBindingsHaveUniqueExchangeNames()
    {
        var exchangeNames = MessagingTopology.Events
            .Where(binding => binding.Worker)
            .Select(binding => binding.ExchangeName)
            .ToArray();

        Assert.That(exchangeNames, Is.Unique);
    }

    [Test]
    public void WorkerQueueNameIsDocumented()
    {
        Assert.That(MessagingTopology.WorkerQueue, Is.EqualTo("shubcord-worker"));
    }
}
