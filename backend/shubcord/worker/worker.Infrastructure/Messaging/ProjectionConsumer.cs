using app.Application.Contracts.Events;
using MassTransit;
using worker.Application.Projections;

namespace worker.Infrastructure.Messaging;

internal sealed class ProjectionConsumer(UpdateReadModel projections) :
    IConsumer<ServerCreated>,
    IConsumer<ChannelCreated>,
    IConsumer<InviteCreated>,
    IConsumer<MemberJoined>,
    IConsumer<MemberLeft>,
    IConsumer<MessageCreated>,
    IConsumer<MessageEdited>,
    IConsumer<MessageDeleted>
{
    public Task Consume(ConsumeContext<ServerCreated> context) =>
        projections.ServerCreatedAsync(Validate(context.Message), context.CancellationToken);

    public Task Consume(ConsumeContext<ChannelCreated> context) =>
        projections.ChannelCreatedAsync(Validate(context.Message), context.CancellationToken);

    public Task Consume(ConsumeContext<InviteCreated> context) =>
        projections.InviteCreatedAsync(Validate(context.Message), context.CancellationToken);

    public Task Consume(ConsumeContext<MemberJoined> context) =>
        projections.MemberJoinedAsync(Validate(context.Message), context.CancellationToken);

    public Task Consume(ConsumeContext<MemberLeft> context) =>
        projections.MemberLeftAsync(Validate(context.Message), context.CancellationToken);

    public Task Consume(ConsumeContext<MessageCreated> context) =>
        projections.MessageCreatedAsync(Validate(context.Message), context.CancellationToken);

    public Task Consume(ConsumeContext<MessageEdited> context) =>
        projections.MessageEditedAsync(Validate(context.Message), context.CancellationToken);

    public Task Consume(ConsumeContext<MessageDeleted> context) =>
        projections.MessageDeletedAsync(Validate(context.Message), context.CancellationToken);

    private static T Validate<T>(T message) where T : IntegrationEvent
    {
        if (message.EventVersion != 1 || message.EventId == Guid.Empty)
            throw new NotSupportedException($"Invalid envelope for {typeof(T).Name}, event {message.EventId}.");

        return message;
    }
}
