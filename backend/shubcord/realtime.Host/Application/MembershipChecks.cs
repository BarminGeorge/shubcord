using System.Collections.Concurrent;
using realtime.Host.Integrations;
using realtime.Host.State;
using realtime.Host.Transport;

namespace realtime.Host.Application;

internal sealed class MembershipChecks(
    ServerSubscriptions subscriptions,
    AppUserDirectory directory,
    RealtimeSender sender,
    TimeProvider clock,
    IHostApplicationLifetime lifetime)
{
    private static readonly int[] Delays = [1, 2, 5, 10, 30];
    private readonly ConcurrentDictionary<(Guid UserId, Guid? ServerId), Retry> retries = new();

    public async Task ConnectAsync(Guid userId, string connectionId, CancellationToken aborted)
    {
        var registered = false;
        var disconnected = Array.Empty<PresenceNotification>();
        try
        {
            var changes = await subscriptions.WithUserLockAsync(userId, async () =>
            {
                var (firstConnection, offlineChanges) = subscriptions.Connect(userId, connectionId, aborted);
                registered = true;
                disconnected = offlineChanges;
                if (!firstConnection)
                    return [];

                ClearRetries(userId);
                return await LoadPresenceAsync(userId, null, lifetime.ApplicationStopping);
            }, aborted);
            await sender.SendPresenceAsync(disconnected, lifetime.ApplicationStopping);
            await sender.SendPresenceAsync(changes, lifetime.ApplicationStopping);
        }
        catch when (registered)
        {
            // SignalR skips OnDisconnectedAsync if OnConnectedAsync throws.
            await DisconnectAsync(userId, connectionId);
            throw;
        }
    }

    public async Task DisconnectAsync(Guid userId, string connectionId)
    {
        var changes = await subscriptions.WithUserLockAsync(userId, () =>
        {
            var (lastConnection, notifications) = subscriptions.Disconnect(userId, connectionId);
            if (lastConnection)
                ClearRetries(userId);
            return Task.FromResult(notifications);
        }, CancellationToken.None);
        await sender.SendPresenceAsync(changes, CancellationToken.None);
    }

    private void ClearRetries(Guid userId)
    {
        foreach (var pair in retries.Where(item => item.Key.UserId == userId))
            retries.TryRemove(pair.Key, out _);
    }

    public async Task MembershipChangedAsync(Guid userId, Guid serverId, string name, object payload,
        CancellationToken cancellationToken)
    {
        await RecheckAsync(userId, serverId, cancellationToken);
        await sender.SendAsync(new Notification(name, payload, subscriptions.GetRecipients(serverId)), cancellationToken);
        await sender.SendAsync(new Notification("ServerMembershipChanged", new { serverId },
            subscriptions.GetUserConnections(userId)), cancellationToken);
    }

    public async Task RecheckAsync(Guid userId, Guid serverId, CancellationToken cancellationToken)
    {
        var notification = await subscriptions.WithUserLockAsync(userId,
            () => CheckMembershipAsync(userId, serverId, null, cancellationToken), cancellationToken);
        await sender.SendAsync(notification, cancellationToken);
    }

    public async Task<bool> RecheckTypingMembershipAsync(Guid userId, Guid serverId, string connectionId,
        SubscriptionVersion version, CancellationToken cancellationToken)
    {
        var (current, notification) = await subscriptions.WithUserLockAsync(userId, async () =>
        {
            if (subscriptions.CaptureTypingSubscription(userId, connectionId, serverId).Version != version)
                return (false, (MembershipNotification?)null);

            return (true, await CheckMembershipAsync(userId, serverId, null, cancellationToken));
        }, cancellationToken);
        await sender.SendAsync(notification, cancellationToken);
        return current;
    }

    public async Task RetryAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        await Parallel.ForEachAsync(retries.Where(item => item.Value.Due <= now), cancellationToken, async (item, token) =>
        {
            var (userId, serverId) = item.Key;
            if (serverId is { } id)
            {
                var notification = await subscriptions.WithUserLockAsync(userId, () =>
                    IsCurrentRetry(item.Key, item.Value)
                        ? CheckMembershipAsync(userId, id, item.Value, token)
                        : Task.FromResult<MembershipNotification?>(null), token);
                await sender.SendAsync(notification, token);
            }
            else
            {
                var changes = await subscriptions.WithUserLockAsync(userId, () =>
                    IsCurrentRetry(item.Key, item.Value)
                        ? LoadPresenceAsync(userId, item.Value, token)
                        : Task.FromResult(Array.Empty<PresenceNotification>()), token);
                await sender.SendPresenceAsync(changes, token);
            }
        });
    }

    private bool IsCurrentRetry((Guid UserId, Guid? ServerId) key, Retry retry) =>
        retries.TryGetValue(key, out var current) && ReferenceEquals(current, retry);

    private async Task<PresenceNotification[]> LoadPresenceAsync(Guid userId, Retry? retry, CancellationToken cancellationToken)
    {
        var key = (userId, (Guid?)null);
        if (!subscriptions.HasConnections(userId))
        {
            retries.TryRemove(key, out _);
            return [];
        }

        var servers = await directory.GetServersAsync(userId, cancellationToken);
        if (servers is null)
        {
            ScheduleRetry(key, retry);
            return [];
        }

        retries.TryRemove(key, out _);
        return subscriptions.LoadPresence(userId, servers);
    }

    private async Task<MembershipNotification?> CheckMembershipAsync(Guid userId, Guid serverId, Retry? retry,
        CancellationToken cancellationToken)
    {
        var key = (userId, serverId);
        if (!subscriptions.HasConnections(userId))
        {
            subscriptions.ClearPause(userId, serverId);
            retries.TryRemove(key, out _);
            return null;
        }

        subscriptions.Pause(userId, serverId);

        try
        {
            var isMember = await directory.IsMemberAsync(userId, serverId, cancellationToken);
            if (isMember is null)
            {
                ScheduleRetry(key, retry);
                return null;
            }

            var notification = subscriptions.CompleteMembershipCheck(userId, serverId, isMember.Value);
            retries.TryRemove(key, out _);
            return notification;
        }
        catch
        {
            // A cancelled caller must leave a retry for the other tabs.
            ScheduleRetry(key, retry);
            throw;
        }
    }

    private void ScheduleRetry((Guid UserId, Guid? ServerId) key, Retry? retry)
    {
        var delayIndex = Math.Min((retry?.DelayIndex ?? -1) + 1, Delays.Length - 1);
        var due = clock.GetUtcNow().AddSeconds(Delays[delayIndex] * (0.9 + Random.Shared.NextDouble() * 0.2));
        if (retry is null)
            retries.TryAdd(key, new Retry(due, delayIndex));
        else
            retries[key] = new Retry(due, delayIndex);
    }

    private sealed record Retry(DateTimeOffset Due, int DelayIndex);
}
