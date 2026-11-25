namespace app.Application.Pagination;

public interface ICursorItem
{
    DateTimeOffset CursorAt { get; }

    Guid CursorId { get; }
}
