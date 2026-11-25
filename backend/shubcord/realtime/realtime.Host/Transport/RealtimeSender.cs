using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.AspNetCore.SignalR;
using realtime.Host.State;

namespace realtime.Host.Transport;

internal sealed class RealtimeSender(IHubContext<RealtimeHub> hub, ServerSubscriptions subscriptions)
{
    public const string Name = "Shubcord.Realtime";
    private static readonly ActivitySource Source = new(Name);
    private static readonly Meter Meter = new(Name);
    private static readonly Counter<long> Sends = Meter.CreateCounter<long>("shubcord.realtime.sends");
    private static readonly Histogram<double> MessageDelay = Meter.CreateHistogram<double>(
        "shubcord.realtime.message.delay", "s");
    public static readonly Counter<long> ConsumeErrors = Meter.CreateCounter<long>("shubcord.realtime.consume.errors");
    public static readonly Counter<long> SkippedMessages = Meter.CreateCounter<long>("shubcord.realtime.consume.skipped");
    private readonly ObservableGauge<int> connections = Meter.CreateObservableGauge(
        "shubcord.realtime.connections", () => subscriptions.ConnectionCount);

    public async Task SendAsync(IEnumerable<Notification> notifications, CancellationToken cancellationToken)
    {
        foreach (var notification in notifications)
            await SendAsync(notification, cancellationToken);
    }

    public Task BroadcastAvailabilityAsync(bool isAvailable, CancellationToken cancellationToken) =>
        hub.Clients.All.SendAsync("ServiceStateChanged", new { isAvailable }, cancellationToken);

    public async Task SendAsync(Notification notification, CancellationToken cancellationToken,
        DateTimeOffset? messageCreatedAt = null)
    {
        using var activity = Source.StartActivity("signalr.send", ActivityKind.Producer);
        activity?.SetTag("messaging.operation.name", notification.Name);
        activity?.SetTag("shubcord.recipient_count", notification.Recipients.Length);
        try
        {
            if (notification.Recipients.Length > 0)
            {
                await hub.Clients.Clients(notification.Recipients)
                    .SendAsync(notification.Name, notification.Payload, cancellationToken);
                if (messageCreatedAt is { } createdAt)
                    MessageDelay.Record(Math.Max(0, (DateTimeOffset.UtcNow - createdAt).TotalSeconds));
            }
            Sends.Add(1, new KeyValuePair<string, object?>("event", notification.Name));
        }
        catch
        {
            activity?.SetStatus(ActivityStatusCode.Error);
            throw;
        }
    }
}
