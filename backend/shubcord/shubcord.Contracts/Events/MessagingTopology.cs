namespace app.Application.Contracts.Events;

public sealed record EventBinding(
    Type MessageType,
    string ExchangeName,
    bool Worker,
    bool Realtime);

public static class MessagingTopology
{
    public const string WorkerQueue = "shubcord-worker";

    public const string RealtimeQueue = "shubcord-realtime";

    public const string ServerCreatedExchange = "shubcord.events.server-created";
    public const string ChannelCreatedExchange = "shubcord.events.channel-created";
    public const string InviteCreatedExchange = "shubcord.events.invite-created";
    public const string MemberJoinedExchange = "shubcord.events.member-joined";
    public const string MemberLeftExchange = "shubcord.events.member-left";
    public const string MessageCreatedExchange = "shubcord.events.message-created";
    public const string MessageEditedExchange = "shubcord.events.message-edited";
    public const string MessageDeletedExchange = "shubcord.events.message-deleted";

    public static IReadOnlyList<EventBinding> Events { get; } =
    [
        new(typeof(ServerCreated), ServerCreatedExchange, Worker: true, Realtime: false),
        new(typeof(ChannelCreated), ChannelCreatedExchange, Worker: true, Realtime: true),
        new(typeof(InviteCreated), InviteCreatedExchange, Worker: true, Realtime: false),
        new(typeof(MemberJoined), MemberJoinedExchange, Worker: true, Realtime: true),
        new(typeof(MemberLeft), MemberLeftExchange, Worker: true, Realtime: true),
        new(typeof(MessageCreated), MessageCreatedExchange, Worker: true, Realtime: true),
        new(typeof(MessageEdited), MessageEditedExchange, Worker: true, Realtime: true),
        new(typeof(MessageDeleted), MessageDeletedExchange, Worker: true, Realtime: true)
    ];
}
