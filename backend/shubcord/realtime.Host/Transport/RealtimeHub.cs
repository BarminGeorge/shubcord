using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using realtime.Host.Application;
using realtime.Host.Health;
using realtime.Host.Integrations;
using realtime.Host.State;

namespace realtime.Host.Transport;

internal sealed class RealtimeHub(
    ServerSubscriptions subscriptions,
    AppUserDirectory directory,
    MembershipChecks checks,
    RealtimeSender sender,
    RealtimeHealth health,
    TimeProvider clock,
    ILogger<RealtimeHub> logger) : Hub
{
    private Guid UserId => Guid.Parse(Context.UserIdentifier!);

    public override async Task OnConnectedAsync()
    {
        try
        {
            await checks.ConnectAsync(UserId, Context.ConnectionId, Context.ConnectionAborted);
            logger.LogInformation(
                "Realtime connection {ConnectionId} opened for user {UserId}.", Context.ConnectionId, UserId);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception,
                "Realtime connection {ConnectionId} failed for user {UserId}.", Context.ConnectionId, UserId);
            throw;
        }
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        await checks.DisconnectAsync(UserId, Context.ConnectionId);
        if (exception is null)
            logger.LogInformation(
                "Realtime connection {ConnectionId} closed for user {UserId}.", Context.ConnectionId, UserId);
        else
            logger.LogWarning(exception,
                "Realtime connection {ConnectionId} closed for user {UserId} with an error.",
                Context.ConnectionId, UserId);
    }

    public Task<PresenceSnapshot> SubscribeServer(string? serverId)
    {
        var id = ParseServerId(serverId);
        EnsureReady();
        return subscriptions.WithUserLockAsync(UserId, async () =>
        {
            subscriptions.CheckSubscription(UserId, Context.ConnectionId, id, false);
            if (!await CheckAppAsync(token => directory.IsMemberAsync(UserId, id, token)))
            {
                subscriptions.Unsubscribe(Context.ConnectionId, id);
                throw new HubException("server.membership_required");
            }

            Context.ConnectionAborted.ThrowIfCancellationRequested();
            EnsureReady();
            return subscriptions.Subscribe(Context.ConnectionId, id);
        }, Context.ConnectionAborted);
    }

    public Task UnsubscribeServer(string? serverId)
    {
        var id = ParseServerId(serverId);
        return subscriptions.WithUserLockAsync(UserId,
            () => Task.FromResult(subscriptions.Unsubscribe(Context.ConnectionId, id)), Context.ConnectionAborted);
    }

    public PresenceSnapshot GetPresence(Guid serverId)
    {
        ValidateServer(serverId);
        EnsureReady();
        return subscriptions.GetPresence(UserId, Context.ConnectionId, serverId);
    }

    public async Task StartTyping(Guid serverId, Guid channelId)
    {
        ValidateServer(serverId);
        if (channelId == Guid.Empty)
            throw new HubException("validation_error");
        EnsureReady();

        var subscription = subscriptions.TypingSubscription(UserId, Context.ConnectionId, serverId);
        if (!await CheckAppAsync(token => directory.IsMemberAsync(UserId, serverId, token)))
        {
            await checks.RecheckAsync(UserId, serverId, Context.ConnectionAborted);
            throw new HubException("server.membership_required");
        }
        if (!await CheckAppAsync(token => directory.ChannelExistsAsync(serverId, channelId, token)))
            throw new HubException("resource.not_found");

        Context.ConnectionAborted.ThrowIfCancellationRequested();
        EnsureReady();
        var notification = subscriptions.StartTyping(UserId, Context.ConnectionId, serverId, channelId,
            subscription, clock.GetUtcNow());
        if (notification is not null)
            await sender.SendAsync(notification, Context.ConnectionAborted);
    }

    private void EnsureReady()
    {
        if (!health.AllowHubMethods)
            throw new HubException("service_unavailable");
    }

    private static void ValidateServer(Guid serverId)
    {
        if (serverId == Guid.Empty)
            throw new HubException("validation_error");
    }

    private static Guid ParseServerId(string? serverId) =>
        Guid.TryParseExact(serverId, "D", out var id) && id != Guid.Empty
            ? id
            : throw new HubException("validation_error");

    private async Task<bool> CheckAppAsync(Func<CancellationToken, Task<bool>> action)
    {
        var token = Context.ConnectionAborted;
        try
        {
            return await action(token);
        }
        catch (Exception exception) when (AppUserDirectory.IsUnavailable(exception, token))
        {
            throw new HubException("service_unavailable");
        }
    }
}
