using app.Application.Abstractions.Repositories;
using app.Domain.Common;
using app.Infrastructure.Messaging;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace app.Infrastructure.Persistence;

internal sealed class UnitOfWork(AppDbContext dbContext, IPublishEndpoint publishEndpoint) : IUnitOfWork
{
    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        var entities = dbContext.ChangeTracker.Entries()
            .Select(entry => entry.Entity)
            .OfType<Entity>()
            .Distinct()
            .ToArray();

        var domainEvents = entities
            .SelectMany(entity => entity.DomainEvents)
            .ToArray();

        foreach (var domainEvent in domainEvents)
        {
            var message = DomainEventMapper.Map(domainEvent);
            await publishEndpoint.Publish(message, message.GetType(), cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        foreach (var entity in entities)
            entity.ClearDomainEvents();
    }
}
