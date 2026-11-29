using realtime.Host.Health;
using realtime.Host.Integrations;
using realtime.Host.State;
using realtime.Host.Transport;

namespace realtime.Host.Application;

internal sealed class TypingCommands(
    ServerSubscriptions subscriptions,
    AppUserDirectory directory,
    MembershipChecks checks,
    RealtimeHealth health,
    RealtimeSender sender,
    TimeProvider clock)
{
    public async Task<TypingResult> StartAsync(Guid userId, string connectionId, Guid serverId, Guid channelId,
        CancellationToken aborted)
    {
        if (!health.AllowHubMethods)
            return TypingResult.Unavailable;

        var (isPaused, version) = subscriptions.CaptureTypingSubscription(userId, connectionId, serverId);
        if (isPaused)
            return TypingResult.Unavailable;
        if (version is null)
            return TypingResult.SubscriptionRequired;

        var membership = await directory.IsMemberAsync(userId, serverId, aborted);
        if (membership is null)
            return TypingResult.Unavailable;
        if (membership is false)
        {
            if (subscriptions.CaptureTypingSubscription(userId, connectionId, serverId).IsPaused)
                return TypingResult.Unavailable;

            return await checks.RecheckTypingMembershipAsync(userId, serverId, connectionId, version, aborted)
                ? TypingResult.MembershipRequired
                : TypingResult.Completed;
        }

        var channel = await directory.ChannelExistsAsync(serverId, channelId, aborted);
        aborted.ThrowIfCancellationRequested();
        if (!health.AllowHubMethods)
            return TypingResult.Unavailable;
        if (channel is not true)
        {
            var current = subscriptions.CaptureTypingSubscription(userId, connectionId, serverId);
            if (current.IsPaused || channel is null)
                return TypingResult.Unavailable;
            return current.Version == version ? TypingResult.ChannelNotFound : TypingResult.Completed;
        }

        var (paused, notification) = subscriptions.TryStartTyping(userId, connectionId, serverId, channelId, version,
            clock.GetUtcNow());
        if (paused)
            return TypingResult.Unavailable;
        if (notification is not null)
            await sender.SendTypingAsync(notification, aborted);

        return TypingResult.Completed;
    }
}

internal enum TypingResult
{
    Completed,
    SubscriptionRequired,
    MembershipRequired,
    ChannelNotFound,
    Unavailable
}
