using realtime.Host.Health;
using realtime.Host.Integrations;
using realtime.Host.State;

namespace realtime.Host.Application;

internal sealed class SubscriptionCommands(ServerSubscriptions subscriptions, AppUserDirectory directory, RealtimeHealth health)
{
    public Task<SubscriptionResult> SubscribeAsync(Guid userId, string connectionId, Guid serverId, CancellationToken aborted)
    {
        if (!health.AllowHubMethods)
            return Task.FromResult(SubscriptionResult.Unavailable);

        return subscriptions.WithUserLockAsync(userId, async () =>
        {
            if (!health.AllowHubMethods || subscriptions.IsPaused(userId, serverId))
                return SubscriptionResult.Unavailable;

            var isMember = await directory.IsMemberAsync(userId, serverId, aborted);
            aborted.ThrowIfCancellationRequested();
            if (isMember is false)
            {
                subscriptions.Unsubscribe(connectionId, serverId);
                return SubscriptionResult.MembershipRequired;
            }

            if (isMember is null || !health.AllowHubMethods)
                return SubscriptionResult.Unavailable;

            subscriptions.Subscribe(connectionId, serverId);
            return SubscriptionResult.Subscribed;
        }, aborted);
    }

    public Task UnsubscribeAsync(Guid userId, string connectionId, Guid serverId, CancellationToken aborted) =>
        subscriptions.WithUserLockAsync(userId,
            () => Task.FromResult(subscriptions.Unsubscribe(connectionId, serverId)), aborted);
}

internal enum SubscriptionResult
{
    Subscribed,
    MembershipRequired,
    Unavailable
}
