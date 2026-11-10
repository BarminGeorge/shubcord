using app.Domain.Channels;
using app.Domain.Common;
using app.Domain.Events;

namespace app.Domain.Servers;

public sealed class Server : Entity
{
    public const string DefaultChannelName = "общее";

    public Guid Id { get; init; }

    public Guid OwnerId { get; init; }

    public string Name { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    private Server(Guid id, Guid ownerId, string name, DateTimeOffset createdAt)
    {
        Id = id;
        OwnerId = ownerId;
        Name = name;
        CreatedAt = createdAt;
    }

    public static ServerCreationResult Create(
        Guid id,
        Guid ownerId,
        string name,
        Guid defaultChannelId,
        DateTimeOffset now)
    {
        var server = new Server(id, ownerId, name, now);
        var ownerMembership = ServerMember.Create(id, ownerId, now);
        var defaultChannel = Channel.Create(defaultChannelId, id, DefaultChannelName, ownerId, now).Value!;

        server.Raise(new ServerCreated(id, ownerId, name, now));

        return new ServerCreationResult(server, ownerMembership, defaultChannel);
    }

    public bool IsOwner(Guid userId) => OwnerId == userId;
}
