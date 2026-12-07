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
        where T : class
    {
        if (context.Message is IntegrationEvent)
            WorkerMetrics.Failed(typeof(T).Name);

        return Task.CompletedTask;
    }

    public Task ReceiveFault(ReceiveContext context, Exception exception) => Task.CompletedTask;
}
