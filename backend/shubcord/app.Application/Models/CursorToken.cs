using System.Text;
using System.Text.Json;

namespace app.Application.Models;

public static class CursorToken
{
    public static string Encode(DateTimeOffset createdAt, Guid id)
    {
        var payload = JsonSerializer.Serialize(new CursorPayload(createdAt, id));
        return ToBase64Url(Encoding.UTF8.GetBytes(payload));
    }

    public static bool TryDecode(
        string? token,
        out (DateTimeOffset CreatedAt, Guid Id) cursor)
    {
        cursor = default;

        if (string.IsNullOrWhiteSpace(token))
            return false;

        try
        {
            var bytes = FromBase64Url(token);
            var payload = JsonSerializer.Deserialize<CursorPayload>(bytes);
            if (payload is null)
                return false;

            cursor = (payload.CreatedAt, payload.Id);
            return true;
        }
        catch (Exception exception)
            when (exception is FormatException or JsonException)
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

    private sealed record CursorPayload(DateTimeOffset CreatedAt, Guid Id);
}
