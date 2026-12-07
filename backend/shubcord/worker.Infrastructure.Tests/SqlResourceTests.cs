using Npgsql;
using worker.Infrastructure.Persistence;

namespace worker.Infrastructure.Tests;

[TestFixture]
public class SqlResourceTests
{
    [Test]
    public void EveryResourceHasParametersAndParsesThem()
    {
        foreach (var name in SqlResources.Names)
        {
            var sql = SqlResources.Load(name);
            Assert.Multiple(() =>
            {
                Assert.That(sql, Is.Not.Empty, name);
                Assert.That(SqlParameters.NamesIn(sql), Is.Not.Empty, name);
            });
        }
    }

    [Test]
    public void EverySqlParameterIsRegistered()
    {
        foreach (var name in SqlResources.Names)
        {
            foreach (var parameter in SqlParameters.NamesIn(SqlResources.Load(name)))
                Assert.That(SqlParameters.IsRegistered(parameter), Is.True, $"{name}: @{parameter}");
        }
    }

    [Test]
    public void EveryRegisteredParameterIsUsed()
    {
        var used = SqlResources.Names
            .SelectMany(name => SqlParameters.NamesIn(SqlResources.Load(name)))
            .ToHashSet(StringComparer.Ordinal);

        foreach (var name in SqlParameters.RegisteredNames)
            Assert.That(used, Does.Contain(name), $"Parameter '@{name}' is not used by any SQL resource.");
    }

    [Test]
    public void AddTo_ThrowsWhenParameterIsMissing()
    {
        var values = new Dictionary<string, object?>();

        var exception = Assert.Throws<InvalidOperationException>(
            () => SqlParameters.AddTo(new NpgsqlCommand().Parameters, "SELECT @id", values));
        Assert.That(exception!.Message, Does.Contain("@id"));
    }

    [Test]
    public void AddTo_ThrowsWhenParameterIsUnknown()
    {
        var values = new Dictionary<string, object?>
        {
            ["id"] = Guid.NewGuid(),
            ["extra"] = 1
        };

        var exception = Assert.Throws<InvalidOperationException>(
            () => SqlParameters.AddTo(new NpgsqlCommand().Parameters, "SELECT @id", values));
        Assert.That(exception!.Message, Does.Contain("@extra"));
    }

    [Test]
    public void EnsureAllUsed_ThrowsWhenParameterIsUnused()
    {
        var values = new Dictionary<string, object?> { ["id"] = Guid.NewGuid(), ["extra"] = 1 };

        var exception = Assert.Throws<InvalidOperationException>(
            () => SqlParameters.EnsureAllUsed(["SELECT @id"], values));
        Assert.That(exception!.Message, Does.Contain("@extra"));
    }
}
