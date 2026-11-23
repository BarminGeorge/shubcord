using app.Domain.Common;
using app.Domain.Events;
using IntegrationEvents = app.Application.Contracts.Events;

namespace app.Infrastructure.Messaging;

internal static class DomainEventMapper
{
    private const int EventVersion = 1;

    public static IntegrationEvents.IntegrationEvent Map(DomainEvent domainEvent) =>
        domainEvent switch
        {
            MessageCreated domain => new IntegrationEvents.MessageCreated(
                domain.EventId,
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
                domain.EventId,
                EventVersion,
                domain.OccurredAt,
                domain.ActorId,
                domain.MessageId,
                domain.ServerId,
                domain.ChannelId,
                domain.Body,
                domain.CreatedAt,
                domain.EditedAt,
                domain.Revision),
            MessageDeleted domain => new IntegrationEvents.MessageDeleted(
                domain.EventId,
                EventVersion,
                domain.OccurredAt,
                domain.ActorId,
                domain.MessageId,
                domain.ServerId,
                domain.ChannelId,
                domain.CreatedAt,
                domain.EditedAt,
                domain.DeletedAt,
                domain.Revision),
            MemberJoined domain => new IntegrationEvents.MemberJoined(
                domain.EventId,
                EventVersion,
                domain.OccurredAt,
                domain.ActorId,
                domain.ServerId,
                domain.InviteCode,
                domain.JoinedAt),
            MemberLeft domain => new IntegrationEvents.MemberLeft(
                domain.EventId,
                EventVersion,
                domain.OccurredAt,
                domain.ActorId,
                domain.ServerId),
            ChannelCreated domain => new IntegrationEvents.ChannelCreated(
                domain.EventId,
                EventVersion,
                domain.OccurredAt,
                domain.ActorId,
                domain.ChannelId,
                domain.ServerId,
                domain.Name,
                domain.CreatedAt),
            ServerCreated domain => new IntegrationEvents.ServerCreated(
                domain.EventId,
                EventVersion,
                domain.OccurredAt,
                domain.ActorId,
                domain.ServerId,
                domain.Name,
                domain.CreatedAt),
            InviteCreated domain => new IntegrationEvents.InviteCreated(
                domain.EventId,
                EventVersion,
                domain.OccurredAt,
                domain.ActorId,
                domain.InviteId,
                domain.ServerId,
                domain.Code,
                domain.CreatedAt,
                domain.ExpiresAt),
            _ => throw new NotSupportedException(
                $"Domain event '{domainEvent.GetType().FullName}' is not mapped to an integration event.")
        };
}
