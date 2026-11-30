using System.Collections.Concurrent;
using realtime.Host.Integrations;
using realtime.Host.State;
using realtime.Host.Transport;

namespace realtime.Host.Application;

internal sealed class MembershipChecks(
    ServerSubscriptions subscriptions,
    AppUserDirectory directory,
    RealtimeSender sender,
    TimeProvider clock)
{
    private static readonly int[] Delays = [1, 2, 5, 10, 30];
    private readonly ConcurrentDictionary<(Guid UserId, Guid ServerId), Retry> retries = new();

    public Task ConnectAsync(Guid userId, string connectionId, CancellationToken aborted) =>
        subscriptions.WithUserLockAsync(userId, () =>
        {
            if (subscriptions.Connect(userId, connectionId, aborted))
                ClearRetries(userId);
            return Task.CompletedTask;
        }, aborted);

    public Task DisconnectAsync(Guid userId, string connectionId) =>
        subscriptions.WithUserLockAsync(userId, () =>
        {
            if (subscriptions.Disconnect(userId, connectionId))
                ClearRetries(userId);
            return Task.CompletedTask;
        }, CancellationToken.None);

    private void ClearRetries(Guid userId)
    {
        foreach (var pair in retries.Where(item => item.Key.UserId == userId))
            retries.TryRemove(pair.Key, out _);
    }

    public async Task RecheckAsync(Guid userId, Guid serverId, CancellationToken cancellationToken)
    {
        var notification = await subscriptions.WithUserLockAsync(userId,
            () => CheckAsync(userId, serverId, null, cancellationToken), cancellationToken);
        await sender.SendAsync(notification, cancellationToken);
    }

    public async Task RetryAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        await Parallel.ForEachAsync(retries.Where(item => item.Value.Due <= now), cancellationToken, async (item, token) =>
        {
            var (userId, serverId) = item.Key;
            var notification = await subscriptions.WithUserLockAsync(userId, () =>
                retries.TryGetValue(item.Key, out var current) && ReferenceEquals(current, item.Value)
                    ? CheckAsync(userId, serverId, current, token)
                    : Task.FromResult<MembershipNotification?>(null), token);
            await sender.SendAsync(notification, token);
        });
    }

    private async Task<MembershipNotification?> CheckAsync(Guid userId, Guid serverId, Retry? retry,
        CancellationToken cancellationToken)
    {
        var key = (userId, serverId);
        if (retry is null ? !subscriptions.HasConnections(userId) : !subscriptions.HasDesiredSubscription(userId, serverId))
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

    private void ScheduleRetry((Guid UserId, Guid ServerId) key, Retry? retry)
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
