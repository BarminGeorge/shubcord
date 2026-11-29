using Microsoft.AspNetCore.SignalR;
using realtime.Host.Application;
using realtime.Host.State;

namespace realtime.Host.Transport;

internal sealed class RealtimeHub(ServerSubscriptions subscriptions, SubscriptionCommands commands, MembershipChecks checks) : Hub
{
    private Guid UserId => Guid.Parse(Context.UserIdentifier!);

    public override Task OnConnectedAsync()
    {
        subscriptions.Connect(UserId, Context.ConnectionId, Context.ConnectionAborted);
        return Task.CompletedTask;
    }

    public override Task OnDisconnectedAsync(Exception? exception) =>
        checks.DisconnectAsync(UserId, Context.ConnectionId);

    public async Task SubscribeServer(string? serverId)
    {
        var id = ParseServerId(serverId);
        var result = await commands.SubscribeAsync(UserId, Context.ConnectionId, id, Context.ConnectionAborted);
        if (result == SubscriptionResult.MembershipRequired)
            throw new HubException("server.membership_required");
        if (result == SubscriptionResult.Unavailable)
            throw new HubException("service_unavailable");
    }

    public Task UnsubscribeServer(string? serverId) =>
        commands.UnsubscribeAsync(UserId, Context.ConnectionId, ParseServerId(serverId), Context.ConnectionAborted);

    private static Guid ParseServerId(string? serverId) =>
        Guid.TryParseExact(serverId, "D", out var id) && id != Guid.Empty
            ? id
            : throw new HubException("validation_error");
}
