using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using realtime.Host.Integrations;
using realtime.Host.State;

namespace realtime.Host.Transport;

internal sealed class RealtimeHub(ServerSubscriptions subscriptions, AppUserDirectory directory) : Hub
{
    private Guid UserId => Guid.Parse(Context.UserIdentifier!);

    public override Task OnConnectedAsync() => subscriptions.WithUserLockAsync(UserId, () =>
    {
        subscriptions.Connect(Context.ConnectionId, Context.ConnectionAborted);
        return Task.CompletedTask;
    }, Context.ConnectionAborted);

    public override Task OnDisconnectedAsync(Exception? exception) => subscriptions.WithUserLockAsync(UserId, () =>
    {
        subscriptions.Disconnect(Context.ConnectionId);
        return Task.CompletedTask;
    });

    public Task SubscribeServer(Guid serverId) => subscriptions.WithUserLockAsync(UserId, async () =>
    {
        var cancellationToken = Context.ConnectionAborted;
        bool isMember;
        try
        {
            isMember = await directory.IsMemberAsync(UserId, serverId, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException ||
            exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new HubException("service_unavailable");
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (!isMember)
        {
            subscriptions.Unsubscribe(Context.ConnectionId, serverId);
            throw new HubException("server.membership_required");
        }

        subscriptions.Subscribe(Context.ConnectionId, serverId);
    }, Context.ConnectionAborted);

    public Task UnsubscribeServer(Guid serverId) => subscriptions.WithUserLockAsync(UserId, () =>
    {
        subscriptions.Unsubscribe(Context.ConnectionId, serverId);
        return Task.CompletedTask;
    }, Context.ConnectionAborted);
}
