using app.Application.Abstractions;
using app.Application.Abstractions.Queries;
using app.Application.Abstractions.Repositories.Read;
using app.Application.Models;
using app.Domain.Errors;
using FluentResults;

namespace app.Application.Queries;

public sealed class MessageQueries(
    IChannelMessageReadRepository messages,
    IAccessService accessService) : IMessageQueries
{
    private const int DefaultPageSize = 50;
    private const int MaxPageSize = 100;

    public async Task<Result<CursorPagedResult<ChannelMessageRecord>>> GetHistoryAsync(
        Guid serverId,
        Guid channelId,
        string? cursor,
        int limit,
        CancellationToken cancellationToken)
    {
        var access = await accessService.EnsureCanViewChannelAsync(
            serverId,
            channelId,
            cancellationToken);
        if (access.IsFailed)
            return Result.Fail<CursorPagedResult<ChannelMessageRecord>>(access.Errors);

        (DateTimeOffset CreatedAt, Guid Id)? decodedCursor = null;
        if (cursor is not null)
        {
            if (!CursorToken.TryDecode(cursor, out var decoded))
                return Result.Fail<CursorPagedResult<ChannelMessageRecord>>(DomainErrors.InvalidCursor);

            decodedCursor = decoded;
        }

        var pageSize = limit <= 0 ? DefaultPageSize : Math.Min(limit, MaxPageSize);
        var records = await messages.GetHistoryAsync(
            serverId,
            channelId,
            decodedCursor,
            pageSize + 1,
            cancellationToken);

        var hasMore = records.Count > pageSize;
        var items = hasMore
            ? records.Take(pageSize).ToArray()
            : records;

        var nextCursor = hasMore
            ? CursorToken.Encode(items[^1].CreatedAt, items[^1].Id)
            : null;

        return Result.Ok(new CursorPagedResult<ChannelMessageRecord>(
            items,
            nextCursor,
            hasMore));
    }
}
