using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using realtime.Host.Integrations;
using realtime.Host.State;
using realtime.Host.Transport;

namespace realtime.Host.Application;

internal sealed class MembershipChecks(
    ServerSubscriptions subscriptions,
    AppUserDirectory directory,
    RealtimeSender sender,
    TimeProvider clock,
    IHostApplicationLifetime lifetime,
    ILogger<MembershipChecks> logger)
{
    private static readonly int[] Delays = [1, 2, 5, 10, 30];
    private readonly ConcurrentDictionary<(Guid UserId, Guid? ServerId), Retry> retries = new();

    public async Task ConnectAsync(Guid userId, string connectionId, CancellationToken cancellationToken)
    {
        var registered = false;
        Notification[] previousPresence = [];
        Notification[] notifications;
        try
        {
            notifications = await subscriptions.WithUserLockAsync(userId, async () =>
            {
                var (first, changes) = subscriptions.Connect(userId, connectionId, cancellationToken);
                registered = true;
                previousPresence = changes;
                if (!first)
                    return [];

                ClearRetries(userId);
                return await CheckAsync(userId, null, null, cancellationToken);
            }, cancellationToken);
        }
        catch when (registered)
        {
            // SignalR skips OnDisconnectedAsync when OnConnectedAsync fails, so the entry is removed here.
            await DisconnectAsync(userId, connectionId);
            throw;
        }
        finally
        {
            await SendConnectionPresenceAsync(previousPresence);
        }

        await SendConnectionPresenceAsync(notifications);
    }

    public async Task DisconnectAsync(Guid userId, string connectionId)
    {
        var notifications = await subscriptions.WithUserLockAsync(userId, () =>
        {
            var messages = subscriptions.Disconnect(userId, connectionId);
            if (!subscriptions.HasConnections(userId))
                ClearRetries(userId);
            return Task.FromResult(messages);
        }, CancellationToken.None);

        await SendConnectionPresenceAsync(notifications);
    }

    private async Task SendConnectionPresenceAsync(Notification[] notifications)
    {
        try
        {
            await sender.SendAsync(notifications, lifetime.ApplicationStopping);
        }
        catch (OperationCanceledException) when (lifetime.ApplicationStopping.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not send realtime connection presence notifications.");
        }
    }

    private void ClearRetries(Guid userId)
    {
        foreach (var key in retries.Keys.Where(key => key.UserId == userId))
            retries.TryRemove(key, out _);
    }

    public async Task MembershipChangedAsync(Guid userId, Guid serverId, string name, object payload,
        CancellationToken cancellationToken)
    {
        await RecheckAsync(userId, serverId, cancellationToken);
        await sender.SendAsync(new Notification(name, payload, subscriptions.GetRecipients(serverId)), cancellationToken);
        await sender.SendAsync(subscriptions.MembershipChanged(userId, serverId), cancellationToken);
    }

    public async Task RecheckAsync(Guid userId, Guid serverId, CancellationToken cancellationToken)
    {
        var notifications = await subscriptions.WithUserLockAsync(userId,
            () => CheckAsync(userId, serverId, null, cancellationToken), cancellationToken);
        await sender.SendAsync(notifications, cancellationToken);
    }

    public async Task RetryAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        await Parallel.ForEachAsync(retries.Where(item => item.Value.Due <= now), cancellationToken, async (item, token) =>
        {
            var (userId, serverId) = item.Key;
            try
            {
                var notifications = await subscriptions.WithUserLockAsync(userId, () =>
                    retries.TryGetValue(item.Key, out var current) && ReferenceEquals(current, item.Value)
                        ? CheckAsync(userId, serverId, current, token)
                        : Task.FromResult<Notification[]>([]), token);
                await sender.SendAsync(notifications, token);
            }
            catch (Exception exception) when (!token.IsCancellationRequested)
            {
                logger.LogWarning(exception,
                    "Realtime membership retry failed for user {UserId} and server {ServerId}.",
                    userId, serverId);
            }
        });
    }

    private async Task<Notification[]> CheckAsync(Guid userId, Guid? serverId, Retry? retry,
        CancellationToken cancellationToken)
    {
        var key = (userId, serverId);
        if (!subscriptions.HasConnections(userId))
        {
            retries.TryRemove(key, out _);
            return [];
        }

        if (serverId is { } server)
            subscriptions.Pause(userId, server);

        try
        {
            var notifications = serverId is { } id
                ? subscriptions.CompleteMembershipCheck(userId, id, await directory.IsMemberAsync(userId, id, cancellationToken))
                : subscriptions.LoadPresence(userId, await directory.GetServersAsync(userId, cancellationToken));
            retries.TryRemove(key, out _);
            return notifications;
        }
        catch (Exception exception)
        {
            // Any failure, including a cancelled caller, must leave a retry behind:
            // otherwise the pair stays paused for the user's other tabs.
            var delay = ScheduleRetry(key, retry);
            if (AppUserDirectory.IsUnavailable(exception, cancellationToken))
            {
                logger.LogDebug(exception,
                    "Realtime membership check is unavailable for user {UserId} and server {ServerId}; retrying in {Delay}.",
                    userId, serverId, delay);
                return [];
            }

            if (retry is null)
                logger.LogWarning(exception,
                    "Realtime membership check failed for user {UserId} and server {ServerId}.",
                    userId, serverId);
            throw;
        }
    }

    private TimeSpan ScheduleRetry((Guid UserId, Guid? ServerId) key, Retry? retry)
    {
        var delayIndex = Math.Min((retry?.DelayIndex ?? -1) + 1, Delays.Length - 1);
        var delay = TimeSpan.FromSeconds(Delays[delayIndex] * (0.9 + Random.Shared.NextDouble() * 0.2));
        var due = clock.GetUtcNow().Add(delay);
        if (retry is null)
            retries.TryAdd(key, new Retry(due, delayIndex));
        else
            retries[key] = new Retry(due, delayIndex);

        return delay;
    }

    private sealed record Retry(DateTimeOffset Due, int DelayIndex);
}
