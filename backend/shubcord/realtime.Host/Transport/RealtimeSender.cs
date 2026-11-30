using Microsoft.AspNetCore.SignalR;
using realtime.Host.State;

namespace realtime.Host.Transport;

internal sealed class RealtimeSender(IHubContext<RealtimeHub> hub)
{
    public Task SendAsync(Notification notification, CancellationToken cancellationToken) =>
        notification.Recipients.Length == 0
            ? Task.CompletedTask
            : hub.Clients.Clients(notification.Recipients).SendAsync(notification.Name, notification.Payload, cancellationToken);

    public async Task SendAsync(MembershipNotification? notification, CancellationToken cancellationToken)
    {
        if (notification is null)
            return;

        var serverId = notification.ServerId;
        if (notification.Recipients.Length != 0)
        {
            var clients = hub.Clients.Clients(notification.Recipients);
            if (notification.IsMember)
                await clients.SendAsync("ServerResyncRequired", new { serverId }, cancellationToken);
            else
                await clients.SendAsync("ServerAccessRevoked", new { serverId, code = "server.membership_required" }, cancellationToken);
        }

        if (notification.Presence is { } presence)
            await SendPresenceAsync(presence, cancellationToken);
    }

    public Task SendTypingAsync(TypingNotification notification, CancellationToken cancellationToken) =>
        notification.Recipients.Length == 0
            ? Task.CompletedTask
            : hub.Clients.Clients(notification.Recipients).SendAsync("TypingStarted",
                new { notification.ServerId, notification.ChannelId, notification.UserId, notification.ExpiresAt }, cancellationToken);

    public async Task SendPresenceAsync(PresenceNotification[] changes, CancellationToken cancellationToken)
    {
        foreach (var change in changes)
            await SendPresenceAsync(change, cancellationToken);
    }

    private Task SendPresenceAsync(PresenceNotification change, CancellationToken cancellationToken) =>
        change.Recipients.Length == 0
            ? Task.CompletedTask
            : hub.Clients.Clients(change.Recipients).SendAsync("PresenceChanged",
                new { change.ServerId, change.UserId, change.IsOnline }, cancellationToken);
}

internal sealed record Notification(string Name, object Payload, string[] Recipients);
