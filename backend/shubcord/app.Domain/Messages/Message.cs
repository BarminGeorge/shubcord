using app.Domain.Common;
using app.Domain.Errors;
using app.Domain.Events;
using app.Domain.Servers;
using FluentResults;

namespace app.Domain.Messages;

public sealed class Message : Entity
{
    public Guid Id { get; private init; }

    public Guid ServerId { get; private init; }

    public Guid ChannelId { get; private init; }

    public Guid AuthorId { get; private init; }

    public string? Body { get; private set; }

    public DateTimeOffset CreatedAt { get; private init; }

    public DateTimeOffset? EditedAt { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public int Revision { get; private set; }

    public bool IsDeleted => DeletedAt is not null;

    private Message(
        Guid id,
        Guid serverId,
        Guid channelId,
        Guid authorId,
        string body,
        DateTimeOffset createdAt)
    {
        Id = id;
        ServerId = serverId;
        ChannelId = channelId;
        AuthorId = authorId;
        Body = body;
        CreatedAt = createdAt;
        Revision = 1;
    }

    public static Message Create(
        Guid id,
        Guid serverId,
        Guid channelId,
        Guid authorId,
        string body,
        DateTimeOffset now)
    {
        var message = new Message(id, serverId, channelId, authorId, body, now);
        message.Raise(new MessageCreated(
            id,
            serverId,
            channelId,
            authorId,
            body,
            now,
            null,
            null,
            message.Revision));

        return message;
    }

    public Result Edit(Guid actorId, bool isMember, int expectedRevision, string newBody, DateTimeOffset now)
    {
        var access = ServerAccessPolicy.EnsureCanModifyMessage(this, actorId, isMember);
        if (access.IsFailed)
            return access;

        if (IsDeleted)
            return Result.Fail(DomainErrors.MessageDeleted);

        if (Revision != expectedRevision)
            return Result.Fail(DomainErrors.MessageVersionConflict);

        if (Body == newBody)
            return Result.Ok();

        Body = newBody;
        EditedAt = now;
        Revision++;

        Raise(new MessageEdited(
            Id,
            ServerId,
            ChannelId,
            AuthorId,
            newBody,
            CreatedAt,
            now,
            DeletedAt,
            Revision));

        return Result.Ok();
    }

    public Result Delete(Guid actorId, bool isMember, int expectedRevision, DateTimeOffset now)
    {
        var access = ServerAccessPolicy.EnsureCanModifyMessage(this, actorId, isMember);
        if (access.IsFailed)
            return access;

        if (Revision != expectedRevision)
            return Result.Fail(DomainErrors.MessageVersionConflict);

        if (IsDeleted)
            return Result.Ok();

        Body = null;
        DeletedAt = now;
        Revision++;

        Raise(new MessageDeleted(
            Id,
            ServerId,
            ChannelId,
            AuthorId,
            Body,
            CreatedAt,
            EditedAt,
            now,
            Revision));

        return Result.Ok();
    }
}
