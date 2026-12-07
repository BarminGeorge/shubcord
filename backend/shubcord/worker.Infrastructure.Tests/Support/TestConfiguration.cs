using Microsoft.Extensions.Configuration;

namespace worker.Infrastructure.Tests;

internal static class TestConfiguration
{
    public static IConfiguration Create(string connectionString) => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Postgres"] = connectionString,
            ["RabbitMq:Host"] = "localhost",
            ["RabbitMq:Username"] = "guest",
            ["RabbitMq:Password"] = "guest"
        })
        .Build();
}
