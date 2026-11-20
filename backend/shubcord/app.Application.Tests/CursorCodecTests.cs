using app.Application.Pagination;
using NUnit.Framework;

namespace app.Application.Tests;

[TestFixture]
public class CursorCodecTests
{
    private readonly CursorCodec _codec = new();
    private readonly DateTimeOffset _now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);
    private readonly Guid _id = Guid.NewGuid();

    [Test]
    public void EncodeAndTryDecode_RoundTripsValues()
    {
        var token = _codec.Encode((_now, _id));

        var decoded = _codec.TryDecode(token, out var cursor);

        Assert.That(decoded, Is.True);
        Assert.That(cursor.CreatedAt, Is.EqualTo(_now));
        Assert.That(cursor.Id, Is.EqualTo(_id));
    }

    [Test]
    public void TryDecode_WhenTokenIsGarbage_ReturnsFalse()
    {
        Assert.That(_codec.TryDecode("not-a-cursor", out _), Is.False);
    }

    [Test]
    public void TryDecode_WhenTokenIsTooLong_ReturnsFalse()
    {
        Assert.That(_codec.TryDecode(new string('a', 2048), out _), Is.False);
    }
}
