using realtime.Host.Health;
using realtime.Host.Integrations;
using realtime.Host.State;

namespace realtime.Host.Application;

internal sealed class SubscriptionCommands(ServerSubscriptions subscriptions, AppUserDirectory directory, RealtimeHealth health)
{
    public Task<PresenceResult> SubscribeAsync(Guid userId, string connectionId, Guid serverId, CancellationToken aborted)
    {
        if (!health.AllowHubMethods)
            return Task.FromResult(new PresenceResult(SubscriptionResult.Unavailable));

        return subscriptions.WithUserLockAsync(userId, async () =>
        {
            if (!health.AllowHubMethods || subscriptions.IsPaused(userId, serverId))
                return new PresenceResult(SubscriptionResult.Unavailable);

            var isMember = await directory.IsMemberAsync(userId, serverId, aborted);
            aborted.ThrowIfCancellationRequested();
            if (isMember is false)
            {
                subscriptions.Unsubscribe(connectionId, serverId);
                return new PresenceResult(SubscriptionResult.MembershipRequired);
            }

            if (isMember is null || !health.AllowHubMethods)
                return new PresenceResult(SubscriptionResult.Unavailable);

            return new PresenceResult(SubscriptionResult.Subscribed, subscriptions.Subscribe(connectionId, serverId));
        }, aborted);
    }

    public PresenceResult GetPresence(Guid userId, string connectionId, Guid serverId)
    {
        if (!health.AllowHubMethods)
            return new(SubscriptionResult.Unavailable);

        var (isPaused, snapshot) = subscriptions.ReadPresence(userId, connectionId, serverId);
        if (isPaused)
            return new(SubscriptionResult.Unavailable);
        return snapshot is null
            ? new(SubscriptionResult.SubscriptionRequired)
            : new(SubscriptionResult.Subscribed, snapshot);
    }

    public Task UnsubscribeAsync(Guid userId, string connectionId, Guid serverId, CancellationToken aborted) =>
        subscriptions.WithUserLockAsync(userId,
            () => Task.FromResult(subscriptions.Unsubscribe(connectionId, serverId)), aborted);
}

internal enum SubscriptionResult
{
    Subscribed,
    MembershipRequired,
    SubscriptionRequired,
    Unavailable
}

internal sealed record PresenceResult(SubscriptionResult Status, PresenceSnapshot? Snapshot = null);
