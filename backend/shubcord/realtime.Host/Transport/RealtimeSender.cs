using Microsoft.AspNetCore.SignalR;
using realtime.Host.State;

namespace realtime.Host.Transport;

internal sealed class RealtimeSender(IHubContext<RealtimeHub> hub)
{
    public Task SendAsync(MembershipNotification? notification, CancellationToken cancellationToken)
    {
        if (notification is null || notification.Recipients.Length == 0)
            return Task.CompletedTask;

        var serverId = notification.ServerId;
        var clients = hub.Clients.Clients(notification.Recipients);
        return notification.IsMember
            ? clients.SendAsync("ServerResyncRequired", new { serverId }, cancellationToken)
            : clients.SendAsync("ServerAccessRevoked", new { serverId, code = "server.membership_required" }, cancellationToken);
    }
}
