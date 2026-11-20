using app.Application.Abstractions.Repositories.Write;
using app.Application.Errors;
using app.Domain.Common;
using FluentResults;
using Microsoft.EntityFrameworkCore;

namespace app.Infrastructure.Persistence;

internal sealed class UnitOfWork(AppDbContext dbContext, DomainEventPublisher domainEventPublisher) : IUnitOfWork
{
    public async Task<Result> SaveChangesAsync(CancellationToken ct)
    {
        var entities = dbContext.ChangeTracker.Entries()
            .Select(entry => entry.Entity)
            .OfType<Entity>()
            .Distinct()
            .ToArray();

        await domainEventPublisher.PublishAsync(entities, ct);

        try
        {
            await dbContext.SaveChangesAsync(ct);
        }
        catch (Exception exception)
        {
            // Ожидаемые конфликты БД возвращаем Result'ом; неожиданные исключения
            // обрабатывает middleware в WebAPI.
            var error = PersistenceExceptionTranslator.Translate(exception);
            if (error is null)
                throw;

            foreach (var entity in entities)
                entity.ClearDomainEvents();

            dbContext.ChangeTracker.Clear();

            return Result.Fail(error);
        }

        foreach (var entity in entities)
            entity.ClearDomainEvents();

        return Result.Ok();
    }
}
