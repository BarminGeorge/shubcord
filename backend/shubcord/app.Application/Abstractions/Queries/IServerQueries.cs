using app.Application.Models;
using app.Application.Pagination;
using FluentResults;

namespace app.Application.Abstractions.Queries;

public interface IServerQueries
{
    Task<Result<IReadOnlyList<UserServerWithChannelsRecord>>> GetMineWithChannelsAsync(
        CancellationToken ct);

    Task<Result<IReadOnlyList<ServerMemberRecord>>> GetMembersAsync(Guid serverId, CancellationToken ct);

    Task<Result<CursorPagedResult<ServerJournalRecord>>> GetJournalAsync(
        Guid serverId,
        string? cursor,
        int limit,
        CancellationToken ct);
}
