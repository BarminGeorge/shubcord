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

    public static ServerMember Create(Guid serverId, Guid userId, DateTimeOffset now)
    {
        var member = new ServerMember(serverId, userId, now);
        member.Raise(new MemberJoined(serverId, userId, now));

        return member;
    }

    public static Result<ServerMember> Join(
        Server server,
        Invite invite,
        Guid userId,
        ServerMember? existingMembership,
        DateTimeOffset now)
    {
        if (existingMembership is not null)
            return Result.Ok(existingMembership);

        if (invite.ServerId != server.Id)
            return Result.Fail<ServerMember>(DomainErrors.InviteNotFound);

        var usable = invite.EnsureUsable(now);
        if (usable.IsFailed)
            return Result.Fail<ServerMember>(usable.Errors);

        return Result.Ok(Create(server.Id, userId, now));
    }

    public Result Leave(Server server, DateTimeOffset now)
    {
        var access = ServerAccessPolicy.EnsureCanLeave(server, UserId, true);
        if (access.IsFailed)
            return access;

        Raise(new MemberLeft(ServerId, UserId, now));

        return Result.Ok();
    }
}
