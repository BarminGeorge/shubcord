using app.Domain.Invites;
using app.Domain.Servers;
using FluentResults;

namespace app.Application.Abstractions;

public interface IInviteService
{
    Task<Result<Invite>> CreateAsync(Guid serverId, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<Invite>>> GetAsync(Guid serverId, CancellationToken cancellationToken);

    Task<Result<ServerMember>> JoinAsync(string code, CancellationToken cancellationToken);
}
