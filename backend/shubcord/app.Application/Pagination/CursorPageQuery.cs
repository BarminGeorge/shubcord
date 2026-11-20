namespace app.Application.Pagination;

public sealed record CursorPageQuery(
    (DateTimeOffset CreatedAt, Guid Id)? After,
    int Take,
    CancellationToken Token);
