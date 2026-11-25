using app.Domain.Common;
using app.Infrastructure.Messaging;
using MassTransit;

namespace app.Infrastructure.Persistence;

internal sealed class DomainEventPublisher(IPublishEndpoint publishEndpoint, IntegrationEventEnricher enricher)
{
    public async Task PublishAsync(IReadOnlyCollection<Entity> entities, CancellationToken ct)
    {
        var domainEvents = entities
            .SelectMany(entity => entity.DomainEvents)
            .ToArray();

        foreach (var domainEvent in domainEvents)
        {
            var message = await enricher.EnrichAsync(DomainEventMapper.Map(domainEvent), ct);
            await publishEndpoint.Publish(message, message.GetType(), ct);
        }
    }
}
