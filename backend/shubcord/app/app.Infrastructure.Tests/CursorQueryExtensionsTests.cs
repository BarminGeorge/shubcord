using app.Application.Pagination;
using app.Infrastructure.Persistence;
using NUnit.Framework;

namespace app.Infrastructure.Tests;

[TestFixture]
public class CursorQueryExtensionsTests
{
    private sealed record Item(Guid Id, DateTimeOffset At);

    [Test]
    public void ApplyCursorPage_WhenAfterIsNull_OrdersNewestFirstAndTakesPage()
    {
        var items = Enumerable.Range(1, 5)
            .Select(index => new Item(
                Guid.NewGuid(),
                new DateTimeOffset(2026, 1, index, 0, 0, 0, TimeSpan.Zero)))
            .ToArray();

        var result = items
            .AsQueryable()
            .ApplyCursorPage(new CursorPageQuery(null, 3, CancellationToken.None), item => item.At, item => item.Id)
            .ToArray();

        Assert.That(result, Has.Length.EqualTo(3));
        Assert.That(result[0], Is.EqualTo(items[4]));
        Assert.That(result[1], Is.EqualTo(items[3]));
        Assert.That(result[2], Is.EqualTo(items[2]));
    }

    [Test]
    public void ApplyCursorPage_WhenAfterIsSet_ReturnsItemsStrictlyAfterCursor()
    {
        var older = new Item(Guid.NewGuid(), new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var cursor = new Item(Guid.NewGuid(), new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero));
        var newest = new Item(Guid.NewGuid(), new DateTimeOffset(2026, 1, 3, 0, 0, 0, TimeSpan.Zero));

        var result = new[] { older, cursor, newest }
            .AsQueryable()
            .ApplyCursorPage(
                new CursorPageQuery((cursor.At, cursor.Id), 10, CancellationToken.None),
                item => item.At,
                item => item.Id)
            .ToArray();

        Assert.That(result, Has.Length.EqualTo(1));
        Assert.That(result[0], Is.EqualTo(older));
    }

    [Test]
    public void ApplyCursorPage_WhenTimestampsAreEqual_UsesIdTieBreaker()
    {
        var at = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var oldestId = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var cursorId = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var newestId = Guid.Parse("00000000-0000-0000-0000-000000000003");
        var oldest = new Item(oldestId, at);
        var cursor = new Item(cursorId, at);
        var newest = new Item(newestId, at);

        var result = new[] { oldest, cursor, newest }
            .AsQueryable()
            .ApplyCursorPage(
                new CursorPageQuery((at, cursorId), 10, CancellationToken.None),
                item => item.At,
                item => item.Id)
            .ToArray();

        Assert.That(result, Has.Length.EqualTo(1));
        Assert.That(result[0], Is.EqualTo(oldest));
    }

    [Test]
    public void ApplyCursorPage_WhenTakeIsNegative_ReturnsEmpty()
    {
        var item = new Item(Guid.NewGuid(), new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));

        var result = new[] { item }
            .AsQueryable()
            .ApplyCursorPage(
                new CursorPageQuery(null, -5, CancellationToken.None),
                entry => entry.At,
                entry => entry.Id)
            .ToArray();

        Assert.That(result, Is.Empty);
    }
}
