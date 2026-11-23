using app.Application.Errors;
using FluentResults;

namespace app.Application.Pagination;

public sealed class CursorPageReader(ICursorCodec codec)
{
    internal CursorPageBuilder ReadPage(string? cursor, int limit, DefaultPageSize size)
    {
        return new CursorPageBuilder(this, new CursorPageRequest(cursor, limit, size));
    }

    internal async Task<Result<CursorPagedResult<T>>> ReadAsync<T>(
        CursorPageRequest request,
        Func<CursorPageQuery, Task<IReadOnlyList<T>>> fetchAsync,
        CancellationToken ct)
        where T : ICursorItem
    {
        (DateTimeOffset CursorAt, Guid Id)? decodedCursor = null;
        if (!string.IsNullOrWhiteSpace(request.Cursor))
        {
            if (!codec.TryDecode(request.Cursor, out var decoded))
                return Result.Fail<CursorPagedResult<T>>(ApplicationErrors.InvalidCursor);

            decodedCursor = decoded;
        }

        var size = request.Size.Normalize(request.Limit);
        var records = await fetchAsync(new CursorPageQuery(decodedCursor, size + 1, ct));

        var hasMore = records.Count > size;
        var items = hasMore
            ? records.Take(size).ToArray()
            : records;

        var nextCursor = hasMore
            ? codec.Encode((items[^1].CursorAt, items[^1].CursorId))
            : null;

        return Result.Ok(new CursorPagedResult<T>(items, nextCursor, hasMore));
    }
}

internal sealed class CursorPageBuilder(CursorPageReader reader, CursorPageRequest request)
{
    public CursorPageFetcher<T> From<T>(Func<CursorPageQuery, Task<IReadOnlyList<T>>> fetchAsync)
        where T : ICursorItem
    {
        return new CursorPageFetcher<T>(reader, request, fetchAsync);
    }
}

internal sealed class CursorPageFetcher<T>(
    CursorPageReader reader,
    CursorPageRequest request,
    Func<CursorPageQuery, Task<IReadOnlyList<T>>> fetchAsync)
    where T : ICursorItem
{
    public Task<Result<CursorPagedResult<T>>> ToResultAsync(CancellationToken ct)
    {
        return reader.ReadAsync(request, fetchAsync, ct);
    }
}
