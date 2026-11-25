namespace app.Application.Pagination;

public interface ICursorCodec
{
    string Encode((DateTimeOffset CursorAt, Guid Id) cursor);

    bool TryDecode(string? cursor, out (DateTimeOffset CursorAt, Guid Id) decoded);
}
