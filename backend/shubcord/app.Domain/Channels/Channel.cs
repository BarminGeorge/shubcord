using app.Domain.Common;
using app.Domain.Events;

namespace app.Domain.Channels;

public sealed class Channel : Entity
{
    public Guid Id { get; private init; }

    public Guid ServerId { get; private init; }

    public string Name { get; private init; }

    public Guid CreatedBy { get; private init; }

    public DateTimeOffset CreatedAt { get; private init; }

    private Channel(Guid id, Guid serverId, string name, Guid createdBy, DateTimeOffset createdAt)
    {
        Id = id;
        ServerId = serverId;
        Name = name;
        CreatedBy = createdBy;
        CreatedAt = createdAt;
    }

    public static Channel Create(
        Guid id,
        Guid serverId,
        string name,
        Guid createdBy,
        DateTimeOffset now)
    {
        var channel = new Channel(id, serverId, name, createdBy, now);
        channel.Raise(new ChannelCreated(id, serverId, name, createdBy, now));

        return channel;
    }
}
