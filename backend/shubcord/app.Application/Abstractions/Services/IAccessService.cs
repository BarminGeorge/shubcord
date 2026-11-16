using app.Domain.Messages;
using app.Domain.Servers;
using FluentResults;

namespace app.Application.Abstractions.Services;

public interface IAccessService
{
    Task<Result> EnsureMemberAsync(Guid serverId, CancellationToken cancellationToken);

    Result EnsureOwner(Server server);

    Result EnsureCanCreateChannel(Server server);

    Result EnsureCanCreateInvite(Server server);

    Result EnsureCanLeave(Server server);

    Result EnsureCanModifyMessage(Message message, ServerMember? membership);
}
