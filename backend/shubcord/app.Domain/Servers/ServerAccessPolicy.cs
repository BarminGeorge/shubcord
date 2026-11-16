using app.Domain.Errors;
using app.Domain.Messages;
using FluentResults;

namespace app.Domain.Servers;

public static class ServerAccessPolicy
{
    public static Result EnsureMember(bool isMember) =>
        isMember ? Result.Ok() : Result.Fail(DomainErrors.MembershipRequired);

    public static Result EnsureMember(ServerMember? membership, Guid serverId) =>
        membership is not null && membership.ServerId == serverId
            ? Result.Ok()
            : Result.Fail(DomainErrors.MembershipRequired);

    public static Result EnsureOwner(Server server, Guid userId) =>
        server.IsOwner(userId) ? Result.Ok() : Result.Fail(DomainErrors.OwnerRequired);

    public static Result EnsureCanCreateChannel(Server server, Guid userId) =>
        EnsureOwner(server, userId);

    public static Result EnsureCanCreateInvite(Server server, Guid userId) =>
        EnsureOwner(server, userId);

    public static Result EnsureCanLeave(Server server, Guid userId) =>
        server.IsOwner(userId)
            ? Result.Fail(DomainErrors.OwnerCannotLeave)
            : Result.Ok();

    public static Result EnsureCanModifyMessage(Message message, ServerMember? membership)
    {
        var member = EnsureMember(membership, message.ServerId);
        if (member.IsFailed)
            return member;

        return message.AuthorId == membership!.UserId
            ? Result.Ok()
            : Result.Fail(DomainErrors.MessageNotAuthor);
    }
}
