namespace app.Application.Pagination;

public sealed record CursorPageRequest(string? Cursor, int Limit, DefaultPageSize Size);
