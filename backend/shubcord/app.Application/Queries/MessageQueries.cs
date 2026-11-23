using app.Application.Abstractions;
using app.Application.Abstractions.Queries;
using app.Application.Abstractions.Repositories.Read;
using app.Application.Models;
using app.Application.Pagination;
using FluentResults;

namespace app.Application.Queries;

public sealed class MessageQueries(
    IChannelMessageReadRepository messages,
    IAccessService accessService,
    CursorPageReader cursorPageReader) : IMessageQueries
{
    public async Task<Result<CursorPagedResult<ChannelMessageRecord>>> GetHistoryAsync(
        Guid serverId,
        Guid channelId,
        string? cursor,
        int limit,
        CancellationToken ct)
    {
        var access = await accessService.EnsureChannelMemberAsync(serverId, channelId, ct);
        if (access.IsFailed)
            return Result.Fail<CursorPagedResult<ChannelMessageRecord>>(access.Errors);

        return await cursorPageReader
            .ReadPage(cursor, limit, DefaultPageSize.Messages)
            .From(query => messages.GetHistoryAsync(serverId, channelId, query))
            .ToResultAsync(ct);
    }
}
