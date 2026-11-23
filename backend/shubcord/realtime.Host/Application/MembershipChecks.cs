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

    public async Task ConnectAsync(Guid userId, string connectionId, CancellationToken cancellationToken)
    {
        var notifications = await subscriptions.WithUserLockAsync(userId, async () =>
        {
            if (!subscriptions.Connect(userId, connectionId, cancellationToken))
                return [];

            return await CheckAsync(userId, null, null, lifetime.ApplicationStopping);
        }, cancellationToken);

        await sender.SendAsync(notifications, lifetime.ApplicationStopping);
    }

    public async Task DisconnectAsync(Guid userId, string connectionId)
    {
        var notifications = await subscriptions.WithUserLockAsync(userId, () =>
        {
            var messages = subscriptions.Disconnect(userId, connectionId);
            if (!subscriptions.HasConnections(userId))
            {
                foreach (var key in retries.Keys.Where(key => key.UserId == userId))
                    retries.TryRemove(key, out _);
            }
            return Task.FromResult(messages);
        }, CancellationToken.None);

        await sender.SendAsync(notifications, CancellationToken.None);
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
            var notifications = await subscriptions.WithUserLockAsync(userId, () =>
                retries.TryGetValue(item.Key, out var current) && ReferenceEquals(current, item.Value)
                    ? CheckAsync(userId, serverId, current, token)
                    : Task.FromResult<Notification[]>([]), token);
            await sender.SendAsync(notifications, token);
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
        catch (Exception exception) when (AppUserDirectory.IsUnavailable(exception, cancellationToken))
        {
            var delayIndex = Math.Min((retry?.DelayIndex ?? -1) + 1, Delays.Length - 1);
            var due = clock.GetUtcNow().AddSeconds(Delays[delayIndex] * (0.9 + Random.Shared.NextDouble() * 0.2));
            if (retry is null)
                retries.TryAdd(key, new Retry(due, delayIndex));
            else
                retries[key] = new Retry(due, delayIndex);
            return [];
        }
    }

    private sealed record Retry(DateTimeOffset Due, int DelayIndex);
}
