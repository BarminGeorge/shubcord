using System.Text;
using app.Application.Pagination;
using NUnit.Framework;

namespace app.Application.Tests;

[TestFixture]
public class CursorCodecTests
{
    private readonly CursorCodec codec = new();
    private readonly DateTimeOffset now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);
    private readonly Guid id = Guid.NewGuid();

    [Test]
    public void EncodeAndTryDecode_RoundTripsValues()
    {
        var token = codec.Encode((now, id));

        var decoded = codec.TryDecode(token, out var cursor);

        Assert.That(decoded, Is.True);
        Assert.That(cursor.CursorAt, Is.EqualTo(now));
        Assert.That(cursor.Id, Is.EqualTo(id));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void TryDecode_WhenTokenIsNullOrWhitespace_ReturnsFalse(string? token)
    {
        Assert.That(codec.TryDecode(token, out _), Is.False);
    }

    [Test]
    public void TryDecode_WhenTokenIsGarbage_ReturnsFalse()
    {
        Assert.That(codec.TryDecode("not-a-cursor", out _), Is.False);
    }

    [Test]
    public void TryDecode_WhenTokenIsTooLong_ReturnsFalse()
    {
        Assert.That(codec.TryDecode(new string('a', 2048), out _), Is.False);
    }

    [Test]
    public void TryDecode_WhenPayloadIsNull_ReturnsFalse()
    {
        var token = ToBase64Url("null");
        var paddedToken = ToBase64Url("null ");

        Assert.That(codec.TryDecode(token, out _), Is.False);
        Assert.That(codec.TryDecode(paddedToken, out _), Is.False);
    }

    [Test]
    public void TryDecode_WhenVersionIsUnsupported_ReturnsFalse()
    {
        var token = ToBase64Url($$"""{"Version":2,"CursorAt":"2026-11-15T12:00:00+00:00","Id":"{{id}}"}""");

        Assert.That(codec.TryDecode(token, out _), Is.False);
    }

    [Test]
    public void TryDecode_WhenIdIsEmpty_ReturnsFalse()
    {
        var token = ToBase64Url("""{"Version":1,"CursorAt":"2026-11-15T12:00:00+00:00","Id":"00000000-0000-0000-0000-000000000000"}""");

        Assert.That(codec.TryDecode(token, out _), Is.False);
    }

    private static string ToBase64Url(string json) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(json))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
}
