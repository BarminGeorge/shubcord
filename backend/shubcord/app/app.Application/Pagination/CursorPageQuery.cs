namespace app.Application.Pagination;

public sealed record CursorPageQuery(
    (DateTimeOffset CursorAt, Guid Id)? After,
    int Take,
    CancellationToken Token);
