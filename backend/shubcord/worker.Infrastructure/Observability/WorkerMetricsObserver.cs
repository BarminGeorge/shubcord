using app.Application.Contracts.Events;
using MassTransit;

namespace worker.Infrastructure.Observability;

internal sealed class WorkerMetricsObserver : IReceiveObserver
{
    public Task PreReceive(ReceiveContext context) => Task.CompletedTask;

    public Task PostReceive(ReceiveContext context) => Task.CompletedTask;

    public Task PostConsume<T>(ConsumeContext<T> context, TimeSpan duration, string consumerType)
        where T : class
    {
        if (context.Message is IntegrationEvent message)
            WorkerMetrics.Projected(message, duration);

        return Task.CompletedTask;
    }

    public Task ConsumeFault<T>(ConsumeContext<T> context, TimeSpan duration, string consumerType, Exception exception)
        where T : class =>
        Task.CompletedTask;

    public Task ReceiveFault(ReceiveContext context, Exception exception)
    {
        WorkerMetrics.Failed(FaultEventName(context));
        return Task.CompletedTask;
    }

    private static string FaultEventName(ReceiveContext context)
    {
        var raw = context.TransportHeaders?.Get<string>("MT-MessageType");
        if (string.IsNullOrWhiteSpace(raw))
            return "unknown";

        var messageType = raw.Trim().TrimStart('[').TrimEnd(']').Trim('"').Trim();
        var separator = messageType.LastIndexOf(':');
        var name = separator >= 0 ? messageType[(separator + 1)..] : messageType;
        return string.IsNullOrWhiteSpace(name) ? "unknown" : name.Trim('"', ' ');
    }
}
