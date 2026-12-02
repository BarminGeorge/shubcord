using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.AspNetCore.SignalR;
using realtime.Host.State;

namespace realtime.Host.Transport;

internal sealed class RealtimeSender
{
    public const string Name = "Shubcord.Realtime";
    public const string MessageDelayName = "shubcord.realtime.message.delay";
    private static readonly ActivitySource Source = new(Name);
    private readonly IHubContext<RealtimeHub> hub;
    private readonly TimeProvider clock;
    private readonly Counter<long> sends;
    private readonly Histogram<double> messageDelay;

    public RealtimeSender(IHubContext<RealtimeHub> hub, ServerSubscriptions subscriptions, IMeterFactory meterFactory,
        TimeProvider clock)
    {
        this.hub = hub;
        this.clock = clock;
        var meter = meterFactory.Create(Name);
        sends = meter.CreateCounter<long>("shubcord.realtime.sends");
        messageDelay = meter.CreateHistogram<double>(MessageDelayName, "s");
        meter.CreateObservableGauge("shubcord.realtime.connections", () => subscriptions.ConnectionCount);
    }

    public async Task SendAsync(IEnumerable<Notification> notifications, CancellationToken cancellationToken)
    {
        foreach (var notification in notifications)
            await SendAsync(notification, cancellationToken);
    }

    public Task BroadcastAvailabilityAsync(bool isAvailable, CancellationToken cancellationToken) =>
        hub.Clients.All.SendAsync("ServiceStateChanged", new { isAvailable }, cancellationToken);

    public async Task SendAsync(Notification notification, CancellationToken cancellationToken,
        DateTimeOffset? occurredAt = null)
    {
        if (notification.Recipients.Length == 0)
            return;

        using var activity = Source.StartActivity("signalr.send", ActivityKind.Producer);
        activity?.SetTag("messaging.operation.name", notification.Name);
        activity?.SetTag("shubcord.recipient_count", notification.Recipients.Length);
        try
        {
            await hub.Clients.Clients(notification.Recipients)
                .SendAsync(notification.Name, notification.Payload, cancellationToken);
            if (occurredAt is { } timestamp)
                messageDelay.Record(Math.Max(0, (clock.GetUtcNow() - timestamp).TotalSeconds));
            sends.Add(1, new KeyValuePair<string, object?>("event", notification.Name));
        }
        catch
        {
            activity?.SetStatus(ActivityStatusCode.Error);
            throw;
        }
    }
}
