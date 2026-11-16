using app.Application.Abstractions;
using app.Application.Abstractions.Repositories;
using app.Application.Abstractions.Services;
using app.Domain.Messages;
using app.Domain.Servers;
using FluentResults;

namespace app.Application.Services;

public sealed class AccessService(
    IServerMemberRepository members,
    ICurrentUser currentUser) : IAccessService
{
    public async Task<Result> EnsureMemberAsync(Guid serverId, CancellationToken cancellationToken)
    {
        var isMember = await members.IsMemberAsync(serverId, currentUser.UserId, cancellationToken);
        return ServerAccessPolicy.EnsureMember(isMember);
    }

    public Result EnsureOwner(Server server) =>
        ServerAccessPolicy.EnsureOwner(server, currentUser.UserId);

    public Result EnsureCanCreateChannel(Server server) =>
        ServerAccessPolicy.EnsureCanCreateChannel(server, currentUser.UserId);

    public Result EnsureCanCreateInvite(Server server) =>
        ServerAccessPolicy.EnsureCanCreateInvite(server, currentUser.UserId);

    public Result EnsureCanLeave(Server server) =>
        ServerAccessPolicy.EnsureCanLeave(server, currentUser.UserId);

    public Result EnsureCanModifyMessage(Message message, ServerMember? membership) =>
        ServerAccessPolicy.EnsureCanModifyMessage(message, membership);
}
