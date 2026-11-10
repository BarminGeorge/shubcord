using app.Domain.Errors;
using app.Domain.Messages;
using FluentResults;

namespace app.Domain.Servers;

public static class ServerAccessPolicy
{
    public static Result EnsureMember(bool isMember) =>
        isMember ? Result.Ok() : Result.Fail(DomainErrors.MembershipRequired);

    public static Result EnsureOwner(Server server, Guid userId) =>
        server.IsOwner(userId) ? Result.Ok() : Result.Fail(DomainErrors.OwnerRequired);

    public static Result EnsureCanLeave(Server server, Guid userId, bool isMember)
    {
        var member = EnsureMember(isMember);
        if (member.IsFailed)
            return member;

        return server.IsOwner(userId)
            ? Result.Fail(DomainErrors.OwnerCannotLeave)
            : Result.Ok();
    }

    public static Result EnsureCanModifyMessage(Message message, Guid userId, bool isMember)
    {
        var member = EnsureMember(isMember);
        if (member.IsFailed)
            return member;

        return message.AuthorId == userId
            ? Result.Ok()
            : Result.Fail(DomainErrors.MessageNotAuthor);
    }
}
