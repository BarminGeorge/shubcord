using app.Infrastructure.Persistence.Repositories.Read;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;

namespace app.Infrastructure.Tests;

[TestFixture]
public class ServerJournalReadRepositoryTests
{
    private readonly Guid serverId = Guid.NewGuid();
    private readonly Guid eventId = Guid.NewGuid();

    [Test]
    public void ParsePayload_WhenPayloadIsNullOrWhitespace_ReturnsNull()
    {
        Assert.That(Parse(null), Is.Null);
        Assert.That(Parse(string.Empty), Is.Null);
        Assert.That(Parse("   "), Is.Null);
    }

    [Test]
    public void ParsePayload_WhenPayloadIsInvalidJson_ReturnsNull()
    {
        Assert.That(Parse("{invalid-json"), Is.Null);
    }

    [Test]
    public void ParsePayload_WhenPayloadIsValidJson_ReturnsElement()
    {
        var payload = Parse("""{"value":2}""");

        Assert.That(payload, Is.Not.Null);
        Assert.That(payload.Value.GetProperty("value").GetInt32(), Is.EqualTo(2));
    }

    private System.Text.Json.JsonElement? Parse(string? payload) =>
        ServerJournalReadRepository.ParsePayload(
            payload,
            serverId,
            eventId,
            NullLogger.Instance);
}
