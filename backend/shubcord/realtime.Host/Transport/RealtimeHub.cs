using Microsoft.AspNetCore.SignalR;
using realtime.Host.Application;
using realtime.Host.State;

namespace realtime.Host.Transport;

internal sealed class RealtimeHub(SubscriptionCommands commands, MembershipChecks checks, TypingCommands typing) : Hub
{
    private Guid UserId => Guid.Parse(Context.UserIdentifier!);

    public override Task OnConnectedAsync() =>
        checks.ConnectAsync(UserId, Context.ConnectionId, Context.ConnectionAborted);

    public override Task OnDisconnectedAsync(Exception? exception) =>
        checks.DisconnectAsync(UserId, Context.ConnectionId);

    public async Task<PresenceSnapshot> SubscribeServer(string? serverId)
    {
        var id = ParseId(serverId);
        var result = await commands.SubscribeAsync(UserId, Context.ConnectionId, id, Context.ConnectionAborted);
        return RequireSnapshot(result);
    }

    public Task UnsubscribeServer(string? serverId) =>
        commands.UnsubscribeAsync(UserId, Context.ConnectionId, ParseId(serverId), Context.ConnectionAborted);

    public PresenceSnapshot GetPresence(string? serverId) =>
        RequireSnapshot(commands.GetPresence(UserId, Context.ConnectionId, ParseId(serverId)));

    public async Task StartTyping(string? serverId, string? channelId)
    {
        var result = await typing.StartAsync(UserId, Context.ConnectionId, ParseId(serverId), ParseId(channelId),
            Context.ConnectionAborted);

        var error = result switch
        {
            TypingResult.SubscriptionRequired => "subscription.required",
            TypingResult.MembershipRequired => "server.membership_required",
            TypingResult.ChannelNotFound => "resource.not_found",
            TypingResult.Unavailable => "service_unavailable",
            _ => null
        };
        if (error is not null)
            throw new HubException(error);
    }

    private static PresenceSnapshot RequireSnapshot(PresenceResult result) => result.Status switch
    {
        SubscriptionResult.MembershipRequired => throw new HubException("server.membership_required"),
        SubscriptionResult.SubscriptionRequired => throw new HubException("subscription.required"),
        SubscriptionResult.Unavailable => throw new HubException("service_unavailable"),
        _ => result.Snapshot!
    };

    private static Guid ParseId(string? value) =>
        Guid.TryParseExact(value, "D", out var id) && id != Guid.Empty
            ? id
            : throw new HubException("validation_error");
}
