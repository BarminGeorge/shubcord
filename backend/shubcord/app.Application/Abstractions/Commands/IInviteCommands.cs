using app.Domain.Invites;
using app.Domain.Servers;
using FluentResults;

namespace app.Application.Abstractions.Commands;

public interface IInviteCommands
{
    Task<Result<Invite>> CreateAsync(Guid serverId, CancellationToken cancellationToken);

    Task<Result<ServerMember>> JoinAsync(string code, CancellationToken cancellationToken);
}
