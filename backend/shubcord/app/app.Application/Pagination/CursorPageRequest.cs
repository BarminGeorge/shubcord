namespace app.Application.Pagination;

internal sealed record CursorPageRequest(string? Cursor, int Limit, DefaultPageSize Size);
