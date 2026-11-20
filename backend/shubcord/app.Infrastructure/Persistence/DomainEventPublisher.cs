using app.Domain.Common;
using app.Infrastructure.Messaging;
using MassTransit;

namespace app.Infrastructure.Persistence;

internal sealed class DomainEventPublisher(IPublishEndpoint publishEndpoint)
{
    public async Task PublishAsync(IReadOnlyCollection<Entity> entities, CancellationToken ct)
    {
        var domainEvents = entities
            .SelectMany(entity => entity.DomainEvents)
            .ToArray();

        foreach (var domainEvent in domainEvents)
        {
            var message = DomainEventMapper.Map(domainEvent);
            await publishEndpoint.Publish(message, message.GetType(), ct);
        }
    }
}
