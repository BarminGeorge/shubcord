using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using worker.Infrastructure;

namespace worker.Infrastructure.Tests;

[TestFixture]
public class ConfigurationTests
{
    private const string Postgres = "Host=localhost;Database=shubcord;Username=test;Password=test";

    [Test]
    public void AddWorker_WithoutPostgres_Throws()
    {
        var configuration = CreateConfiguration(("ConnectionStrings:Postgres", null));

        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddWorker(configuration));
    }

    [Test]
    public void ReadRabbitMqSettings_RequiresHost()
    {
        var configuration = CreateConfiguration(("RabbitMq:Host", null));

        Assert.Throws<InvalidOperationException>(() => ServiceCollectionExtensions.ReadRabbitMqSettings(configuration));
    }

    [Test]
    public void ReadRabbitMqSettings_RequiresUsername()
    {
        var configuration = CreateConfiguration(("RabbitMq:Username", null));

        Assert.Throws<InvalidOperationException>(() => ServiceCollectionExtensions.ReadRabbitMqSettings(configuration));
    }

    [Test]
    public void ReadRabbitMqSettings_RequiresPassword()
    {
        var configuration = CreateConfiguration(("RabbitMq:Password", null));

        Assert.Throws<InvalidOperationException>(() => ServiceCollectionExtensions.ReadRabbitMqSettings(configuration));
    }

    [Test]
    public void ReadRabbitMqSettings_UsesDocumentedDefaults()
    {
        var settings = ServiceCollectionExtensions.ReadRabbitMqSettings(CreateConfiguration());

        Assert.Multiple(() =>
        {
            Assert.That(settings.Host, Is.EqualTo("localhost"));
            Assert.That(settings.Port, Is.EqualTo(5672));
            Assert.That(settings.VirtualHost, Is.EqualTo("/"));
            Assert.That(settings.Username, Is.EqualTo("guest"));
            Assert.That(settings.Password, Is.EqualTo("guest"));
        });
    }

    [Test]
    public void ReadRabbitMqSettings_ParsesPortAndVirtualHost()
    {
        var settings = ServiceCollectionExtensions.ReadRabbitMqSettings(
            CreateConfiguration(("RabbitMq:Port", "5673"), ("RabbitMq:VirtualHost", "/shubcord")));

        Assert.Multiple(() =>
        {
            Assert.That(settings.Port, Is.EqualTo(5673));
            Assert.That(settings.VirtualHost, Is.EqualTo("/shubcord"));
        });
    }

    [Test]
    public void ReadRabbitMqSettings_InvalidPort_Throws()
    {
        var configuration = CreateConfiguration(("RabbitMq:Port", "not-a-port"));

        Assert.Throws<InvalidOperationException>(() => ServiceCollectionExtensions.ReadRabbitMqSettings(configuration));
    }

    private static IConfiguration CreateConfiguration(params (string Key, string? Value)[] overrides)
    {
        var values = new Dictionary<string, string?>
        {
            ["ConnectionStrings:Postgres"] = Postgres,
            ["RabbitMq:Host"] = "localhost",
            ["RabbitMq:Username"] = "guest",
            ["RabbitMq:Password"] = "guest"
        };
        foreach (var (key, value) in overrides)
            values[key] = value;

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }
}
