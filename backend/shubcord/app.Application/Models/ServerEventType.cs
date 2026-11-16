namespace app.Application.Models;

public enum ServerEventType
{
    Unknown = 0,
    ServerCreated,
    ChannelCreated,
    InviteCreated,
    MemberJoined,
    MemberLeft,
    MessageEdited,
    MessageDeleted
}
