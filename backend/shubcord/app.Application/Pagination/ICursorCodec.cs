namespace app.Application.Pagination;

public interface ICursorCodec
{
    string Encode((DateTimeOffset CreatedAt, Guid Id) cursor);

    bool TryDecode(string? cursor, out (DateTimeOffset CreatedAt, Guid Id) decoded);
}
