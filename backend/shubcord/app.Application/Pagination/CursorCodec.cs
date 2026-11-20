using System.Text;
using System.Text.Json;

namespace app.Application.Pagination;

public sealed class CursorCodec : ICursorCodec
{
    private const int CurrentVersion = 1;
    private const int MaxTokenLength = 1024;

    public string Encode((DateTimeOffset CreatedAt, Guid Id) cursor)
    {
        var payload = JsonSerializer.Serialize(new CursorPayload(
            CurrentVersion,
            cursor.CreatedAt,
            cursor.Id));

        return ToBase64Url(Encoding.UTF8.GetBytes(payload));
    }

    public bool TryDecode(string? cursor, out (DateTimeOffset CreatedAt, Guid Id) decoded)
    {
        decoded = default;

        if (string.IsNullOrWhiteSpace(cursor) || cursor.Length > MaxTokenLength)
            return false;

        try
        {
            var bytes = FromBase64Url(cursor);
            var payload = JsonSerializer.Deserialize<CursorPayload>(bytes);
            if (payload is null
                || payload.Version != CurrentVersion
                || payload.Id == Guid.Empty)
            {
                return false;
            }

            decoded = (payload.CreatedAt, payload.Id);
            return true;
        }
        catch (Exception exception)
            when (exception is FormatException or JsonException or NotSupportedException)
        {
            return false;
        }
    }

    private static string ToBase64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    private static byte[] FromBase64Url(string value)
    {
        var normalized = value
            .Replace('-', '+')
            .Replace('_', '/');

        normalized = (normalized.Length % 4) switch
        {
            2 => normalized + "==",
            3 => normalized + "=",
            _ => normalized
        };

        return Convert.FromBase64String(normalized);
    }

    private sealed record CursorPayload(int Version, DateTimeOffset CreatedAt, Guid Id);
}
