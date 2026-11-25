using Microsoft.Extensions.Configuration;

namespace app.Infrastructure.Messaging;

internal sealed record RabbitMqOptions(
    string Host,
    string Username,
    string Password,
    ushort Port,
    string VirtualHost)
{
    public static RabbitMqOptions FromConfiguration(IConfiguration configuration) =>
        new(
            GetRequired(configuration, "RabbitMq:Host"),
            GetRequired(configuration, "RabbitMq:Username"),
            GetRequired(configuration, "RabbitMq:Password"),
            ParsePort(configuration["RabbitMq:Port"]),
            configuration["RabbitMq:VirtualHost"] ?? "/");

    private static string GetRequired(IConfiguration configuration, string key)
    {
        var value = configuration[key];

        return string.IsNullOrWhiteSpace(value)
            ? throw new InvalidOperationException($"Configuration value '{key}' is not set.")
            : value;
    }

    private static ushort ParsePort(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return 5672;

        return ushort.TryParse(value, out var port)
            ? port
            : throw new InvalidOperationException(
                $"Configuration value 'RabbitMq:Port' is not a valid port: '{value}'.");
    }
}
