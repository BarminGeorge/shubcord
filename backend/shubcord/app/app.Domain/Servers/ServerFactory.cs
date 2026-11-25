using app.Domain.Channels;

namespace app.Domain.Servers;

public static class ServerFactory
{
    public static ServerCreationResult Create(
        Guid serverId,
        Guid ownerId,
        string name,
        Guid defaultChannelId,
        DateTimeOffset now)
    {
        var server = Server.Create(serverId, ownerId, name, now);
        var ownerMembership = ServerMember.Create(serverId, ownerId, now);
        var defaultChannel = Channel.Create(
            defaultChannelId,
            serverId,
            Server.DefaultChannelName,
            ownerId,
            now);

        return new ServerCreationResult(server, ownerMembership, defaultChannel);
    }
}
