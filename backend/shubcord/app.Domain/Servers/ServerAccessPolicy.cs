using app.Domain.Errors;
using app.Domain.Messages;
using FluentResults;

namespace app.Domain.Servers;

public static class ServerAccessPolicy
{
    public static Result EnsureOwner(Server server, Guid userId) =>
        server.IsOwner(userId) ? Result.Ok() : Result.Fail(DomainErrors.OwnerRequired);

    public static Result EnsureCanLeave(Server server, Guid userId) =>
        server.IsOwner(userId)
            ? Result.Fail(DomainErrors.OwnerCannotLeave)
            : Result.Ok();

    public static Result EnsureCanModifyMessage(Message message, ServerMember? membership)
    {
        if (membership is null || membership.ServerId != message.ServerId)
            return Result.Fail(DomainErrors.MembershipRequired);

        return message.AuthorId == membership.UserId
            ? Result.Ok()
            : Result.Fail(DomainErrors.MessageNotAuthor);
    }
}
