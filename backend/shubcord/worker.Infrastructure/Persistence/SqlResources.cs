using System.Collections.Concurrent;
using System.Reflection;

namespace worker.Infrastructure.Persistence;

internal static class SqlResources
{
    private const string Prefix = "worker.Infrastructure.Persistence.SqlStatements.";

    private static readonly Assembly Assembly = typeof(SqlResources).Assembly;
    private static readonly ConcurrentDictionary<string, string> Cache = new(StringComparer.Ordinal);

    internal static string Load(string name) => Cache.GetOrAdd(name, static key =>
    {
        using var stream = Assembly.GetManifestResourceStream(Prefix + key + ".sql")
            ?? throw new InvalidOperationException($"SQL resource '{key}' was not found.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Trim();
    });

    internal static IReadOnlyList<string> Names => Assembly.GetManifestResourceNames()
        .Where(resource => resource.StartsWith(Prefix, StringComparison.Ordinal)
            && resource.EndsWith(".sql", StringComparison.Ordinal))
        .Select(resource => resource[Prefix.Length..^".sql".Length])
        .Order(StringComparer.Ordinal)
        .ToArray();
}
