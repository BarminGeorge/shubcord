using app.Application.Abstractions.Repositories.Write;
using app.Application.Exceptions;
using app.Domain.Common;
using app.Domain.Errors;
using app.Infrastructure.Messaging;
using FluentResults;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Npgsql;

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

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation
            } postgresException)
        {
            dbContext.ChangeTracker.Clear();
            throw new UniqueConstraintViolationException(
                MapConstraint(postgresException.ConstraintName),
                exception);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            dbContext.ChangeTracker.Clear();
            throw new ConcurrencyConflictException(exception);
        }

        foreach (var entity in entities)
            entity.ClearDomainEvents();
    }

    public async Task<Result> SaveChangesAsync(
        CancellationToken cancellationToken,
        DomainError concurrencyError)
    {
        try
        {
            await SaveChangesAsync(cancellationToken);
            return Result.Ok();
        }
        catch (ConcurrencyConflictException)
        {
            return Result.Fail(concurrencyError);
        }
    }

    private static PersistenceConstraint MapConstraint(string? constraintName) =>
        constraintName switch
        {
            "ux_channel_server_id_name" => PersistenceConstraint.ChannelName,
            "ux_invite_code" => PersistenceConstraint.InviteCode,
            "ux_user_profile_issuer_subject" => PersistenceConstraint.UserProfileIdentity,
            "PK_server_member" => PersistenceConstraint.ServerMember,
            _ => PersistenceConstraint.Other
        };
}
