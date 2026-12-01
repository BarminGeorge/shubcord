using app.Application.Abstractions.Repositories.Write;
using app.Application.Errors;
using app.Domain.Common;
using app.Infrastructure.Observability;
using FluentResults;
using Microsoft.EntityFrameworkCore;

namespace app.Infrastructure.Persistence;

internal sealed class UnitOfWork(AppDbContext dbContext, DomainEventPublisher domainEventPublisher) : IUnitOfWork
{
    public async Task<Result> SaveChangesAsync(CancellationToken ct)
    {
        var entities = dbContext.ChangeTracker.Entries<Entity>()
            .Select(entry => entry.Entity)
            .Where(entity => entity.DomainEvents.Count > 0)
            .Distinct()
            .ToArray();
        var domainEvents = entities.SelectMany(entity => entity.DomainEvents).ToArray();

        await domainEventPublisher.PublishAsync(entities, ct);

        try
        {
            await dbContext.SaveChangesAsync(ct);

            foreach (var domainEvent in domainEvents)
                BusinessMetrics.Record(domainEvent);

            return Result.Ok();
        }
        catch (Exception exception)
        {
            dbContext.ChangeTracker.Clear();

            // Ожидаемые конфликты БД возвращаем Result'ом; неожиданные исключения
            // обрабатывает middleware в WebAPI.
            var error = PersistenceExceptionTranslator.Translate(exception);
            if (error is null)
                throw;

            return Result.Fail(error);
        }
        finally
        {
            ClearDomainEvents(entities);
        }
    }

    private static void ClearDomainEvents(IEnumerable<Entity> entities)
    {
        foreach (var entity in entities)
            entity.ClearDomainEvents();
    }
}
