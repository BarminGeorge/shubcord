using app.Application.Models;
using app.Application.Pagination;
using FluentResults;

namespace app.Application.Abstractions.Queries;

public interface IMessageQueries
{
    Task<Result<CursorPagedResult<ChannelMessageRecord>>> GetHistoryAsync(
        Guid serverId,
        Guid channelId,
        string? cursor,
        int limit,
        CancellationToken ct);
}
