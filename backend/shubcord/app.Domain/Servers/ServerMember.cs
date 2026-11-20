using app.Domain.Common;
using app.Domain.Errors;
using app.Domain.Events;
using app.Domain.Invites;
using FluentResults;

namespace app.Domain.Servers;

public sealed class ServerMember : Entity
{
    public Guid ServerId { get; private init; }

    public Guid UserId { get; private init; }

    public DateTimeOffset JoinedAt { get; private init; }

    private ServerMember(Guid serverId, Guid userId, DateTimeOffset joinedAt)
    {
        ServerId = serverId;
        UserId = userId;
        JoinedAt = joinedAt;
    }

    public static ServerMember Create(Guid serverId, Guid userId, DateTimeOffset now) =>
        Create(serverId, userId, null, now);

    public static ServerMember Create(Guid serverId, Guid userId, string? inviteCode, DateTimeOffset now)
    {
        var member = new ServerMember(serverId, userId, now);
        member.Raise(new MemberJoined(serverId, userId, inviteCode, now));

        return member;
    }

    public static Result<ServerMember> Join(
        Invite invite,
        Guid userId,
        DateTimeOffset now)
    {
        var usable = invite.EnsureUsable(now);
        if (usable.IsFailed)
            return Result.Fail<ServerMember>(usable.Errors);

        return Result.Ok(Create(invite.ServerId, userId, invite.Code, now));
    }

    public Result Leave(Server server, DateTimeOffset now)
    {
        if (server.IsOwner(UserId))
            return Result.Fail(DomainErrors.OwnerCannotLeave);

        Raise(new MemberLeft(ServerId, UserId, now));

        return Result.Ok();
    }
}
