using app.Domain.Common;
using app.Domain.Events;
using IntegrationEvents = app.Application.Contracts.Events;

namespace app.Infrastructure.Messaging;

internal static class DomainEventMapper
{
    private const int EventVersion = 1;

    public static object Map(DomainEvent domainEvent) =>
        domainEvent switch
        {
            MessageCreated domain => new IntegrationEvents.MessageCreated(
                Guid.NewGuid(),
                EventVersion,
                domain.OccurredAt,
                domain.ActorId,
                domain.MessageId,
                domain.ServerId,
                domain.ChannelId,
                domain.AuthorId,
                domain.Body,
                domain.CreatedAt,
                domain.EditedAt,
                domain.DeletedAt,
                domain.Revision),
            MessageEdited domain => new IntegrationEvents.MessageEdited(
                Guid.NewGuid(),
                EventVersion,
                domain.OccurredAt,
                domain.ActorId,
                domain.MessageId,
                domain.ServerId,
                domain.ChannelId,
                domain.AuthorId,
                domain.Body,
                domain.CreatedAt,
                domain.EditedAt,
                domain.DeletedAt,
                domain.Revision),
            MessageDeleted domain => new IntegrationEvents.MessageDeleted(
                Guid.NewGuid(),
                EventVersion,
                domain.OccurredAt,
                domain.ActorId,
                domain.MessageId,
                domain.ServerId,
                domain.ChannelId,
                domain.AuthorId,
                domain.Body,
                domain.CreatedAt,
                domain.EditedAt,
                domain.DeletedAt,
                domain.Revision),
            MemberJoined domain => new IntegrationEvents.MemberJoined(
                Guid.NewGuid(),
                EventVersion,
                domain.OccurredAt,
                domain.ActorId,
                domain.ServerId,
                domain.UserId,
                domain.InviteCode,
                domain.JoinedAt),
            MemberLeft domain => new IntegrationEvents.MemberLeft(
                Guid.NewGuid(),
                EventVersion,
                domain.OccurredAt,
                domain.ActorId,
                domain.ServerId,
                domain.UserId),
            ChannelCreated domain => new IntegrationEvents.ChannelCreated(
                Guid.NewGuid(),
                EventVersion,
                domain.OccurredAt,
                domain.ActorId,
                domain.ChannelId,
                domain.ServerId,
                domain.Name,
                domain.CreatedBy,
                domain.CreatedAt),
            ServerCreated domain => new IntegrationEvents.ServerCreated(
                Guid.NewGuid(),
                EventVersion,
                domain.OccurredAt,
                domain.ActorId,
                domain.ServerId,
                domain.OwnerId,
                domain.Name,
                domain.CreatedAt),
            InviteCreated domain => new IntegrationEvents.InviteCreated(
                Guid.NewGuid(),
                EventVersion,
                domain.OccurredAt,
                domain.ActorId,
                domain.InviteId,
                domain.ServerId,
                domain.CreatedBy,
                domain.Code,
                domain.CreatedAt,
                domain.ExpiresAt),
            _ => throw new NotSupportedException(
                $"Domain event '{domainEvent.GetType().FullName}' is not mapped to an integration event.")
        };
}
