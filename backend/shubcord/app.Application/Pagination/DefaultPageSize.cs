namespace app.Application.Pagination;

internal sealed record DefaultPageSize(int Default, int Max)
{
    public static DefaultPageSize Messages { get; } = new(50, 100);

    public static DefaultPageSize Journal { get; } = new(50, 200);

    public int Normalize(int limit) =>
        limit <= 0 ? Default : Math.Min(limit, Max);
}
