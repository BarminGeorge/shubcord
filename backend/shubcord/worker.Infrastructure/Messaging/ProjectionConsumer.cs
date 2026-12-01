using app.Application.Contracts.Events;
using MassTransit;
using Microsoft.Extensions.Logging;
using worker.Application.Projections;

namespace worker.Infrastructure.Messaging;

internal sealed class ProjectionConsumer(UpdateReadModel projections, ILogger<ProjectionConsumer> logger) :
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
        ConsumeAsync(context, projections.ServerCreatedAsync);

    public Task Consume(ConsumeContext<ChannelCreated> context) =>
        ConsumeAsync(context, projections.ChannelCreatedAsync);

    public Task Consume(ConsumeContext<InviteCreated> context) =>
        ConsumeAsync(context, projections.InviteCreatedAsync);

    public Task Consume(ConsumeContext<MemberJoined> context) =>
        ConsumeAsync(context, projections.MemberJoinedAsync);

    public Task Consume(ConsumeContext<MemberLeft> context) =>
        ConsumeAsync(context, projections.MemberLeftAsync);

    public Task Consume(ConsumeContext<MessageCreated> context) =>
        ConsumeAsync(context, projections.MessageCreatedAsync);

    public Task Consume(ConsumeContext<MessageEdited> context) =>
        ConsumeAsync(context, projections.MessageEditedAsync);

    public Task Consume(ConsumeContext<MessageDeleted> context) =>
        ConsumeAsync(context, projections.MessageDeletedAsync);

    private async Task ConsumeAsync<T>(ConsumeContext<T> context, Func<T, CancellationToken, Task> handle)
        where T : IntegrationEvent
    {
        var message = Validate(context.Message);
        logger.LogInformation("Projecting {EventType} {EventId}", typeof(T).Name, message.EventId);
        await handle(message, context.CancellationToken);
    }

    private static T Validate<T>(T message) where T : IntegrationEvent
    {
        if (message.EventVersion != 1 || message.EventId == Guid.Empty)
            throw new NotSupportedException($"Invalid envelope for {typeof(T).Name}, event {message.EventId}.");

        return message;
    }
}
