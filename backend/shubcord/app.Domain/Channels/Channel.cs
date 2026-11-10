using app.Domain.Common;
using app.Domain.Errors;
using app.Domain.Events;
using FluentResults;

namespace app.Domain.Channels;

public sealed class Channel : Entity
{
    public Guid Id { get; init; }

    public Guid ServerId { get; init; }

    public string Name { get; init; }

    public Guid CreatedBy { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    private Channel(Guid id, Guid serverId, string name, Guid createdBy, DateTimeOffset createdAt)
    {
        Id = id;
        ServerId = serverId;
        Name = name;
        CreatedBy = createdBy;
        CreatedAt = createdAt;
    }

    public static Result<Channel> Create(
        Guid id,
        Guid serverId,
        string name,
        Guid createdBy,
        DateTimeOffset now,
        bool isNameTaken = false)
    {
        if (isNameTaken)
            return Result.Fail<Channel>(DomainErrors.ChannelNameTaken);

        var channel = new Channel(id, serverId, name, createdBy, now);
        channel.Raise(new ChannelCreated(id, serverId, name, createdBy, now));

        return Result.Ok(channel);
    }
}
