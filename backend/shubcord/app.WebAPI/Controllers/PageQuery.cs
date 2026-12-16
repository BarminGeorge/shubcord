namespace app.WebAPI.Controllers;

public sealed record PageQuery(string? Cursor, int Limit = 50);
