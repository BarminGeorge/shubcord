using app.Application.Models;
using app.Domain.Servers;
using FluentResults;

namespace app.Application.Abstractions.Queries;

public interface IServerQueries
{
    Task<Result<IReadOnlyList<UserServerRecord>>> GetMineAsync(CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<UserServerWithChannelsRecord>>> GetMineWithChannelsAsync(
        CancellationToken cancellationToken);

    Task<Result<Server>> GetByIdAsync(Guid serverId, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<ServerMemberRecord>>> GetMembersAsync(Guid serverId, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<ServerJournalRecord>>> GetJournalAsync(Guid serverId, CancellationToken cancellationToken);
}
