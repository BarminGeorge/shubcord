using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Npgsql;
using NpgsqlTypes;

namespace worker.Infrastructure.Persistence;

internal static partial class SqlParameters
{
    private static readonly IReadOnlyDictionary<string, NpgsqlDbType> Types =
        new Dictionary<string, NpgsqlDbType>(StringComparer.Ordinal)
        {
            ["id"] = NpgsqlDbType.Uuid,
            ["server"] = NpgsqlDbType.Uuid,
            ["user"] = NpgsqlDbType.Uuid,
            ["channel"] = NpgsqlDbType.Uuid,
            ["actor"] = NpgsqlDbType.Uuid,
            ["author"] = NpgsqlDbType.Uuid,
            ["creator"] = NpgsqlDbType.Uuid,
            ["event"] = NpgsqlDbType.Uuid,
            ["name"] = NpgsqlDbType.Varchar,
            ["server_name"] = NpgsqlDbType.Varchar,
            ["display_name"] = NpgsqlDbType.Varchar,
            ["actor_name"] = NpgsqlDbType.Varchar,
            ["channel_name"] = NpgsqlDbType.Varchar,
            ["body"] = NpgsqlDbType.Text,
            ["type"] = NpgsqlDbType.Text,
            ["payload"] = NpgsqlDbType.Jsonb,
            ["created"] = NpgsqlDbType.TimestampTz,
            ["occurred"] = NpgsqlDbType.TimestampTz,
            ["expires"] = NpgsqlDbType.TimestampTz,
            ["edited"] = NpgsqlDbType.TimestampTz,
            ["deleted"] = NpgsqlDbType.TimestampTz,
            ["total"] = NpgsqlDbType.Integer,
            ["active"] = NpgsqlDbType.Integer,
            ["revision"] = NpgsqlDbType.Integer,
            ["is_member"] = NpgsqlDbType.Boolean,
            ["is_owner"] = NpgsqlDbType.Boolean
        };

    private static readonly ConcurrentDictionary<string, string[]> TokenCache = new(StringComparer.Ordinal);

    internal static IReadOnlyList<string> RegisteredNames { get; } = Types.Keys.Order(StringComparer.Ordinal).ToArray();

    internal static bool IsRegistered(string name) => Types.ContainsKey(name);

    internal static IReadOnlyList<string> NamesIn(string sql) => TokenCache.GetOrAdd(sql, static statement =>
        ParameterToken().Matches(statement)
            .Select(match => match.Groups[1].Value)
            .Distinct(StringComparer.Ordinal)
            .ToArray());

    internal static void AddTo(
        NpgsqlParameterCollection parameters,
        string sql,
        IReadOnlyDictionary<string, object?> values,
        bool rejectUnknown = true)
    {
        var required = NamesIn(sql);
        foreach (var name in required)
        {
            if (!values.TryGetValue(name, out var value))
                throw new InvalidOperationException($"SQL parameter '@{name}' is not provided.");
            parameters.Add(Create(name, value));
        }

        if (!rejectUnknown)
            return;

        foreach (var name in values.Keys)
        {
            if (!required.Contains(name, StringComparer.Ordinal))
                throw new InvalidOperationException($"SQL parameter '@{name}' is not referenced by the statement.");
        }
    }

    internal static void EnsureAllUsed(IEnumerable<string> sqlStatements, IReadOnlyDictionary<string, object?> values)
    {
        var used = sqlStatements.SelectMany(NamesIn).ToHashSet(StringComparer.Ordinal);
        foreach (var name in values.Keys)
        {
            if (!used.Contains(name))
                throw new InvalidOperationException($"SQL parameter '@{name}' is not referenced by any statement.");
        }
    }

    private static NpgsqlParameter Create(string name, object? value)
    {
        if (!Types.TryGetValue(name, out var type))
            throw new InvalidOperationException($"SQL parameter '@{name}' is not registered in {nameof(SqlParameters)}.");

        return new NpgsqlParameter(name, type) { Value = value ?? DBNull.Value };
    }

    [GeneratedRegex("@([A-Za-z_][A-Za-z0-9_]*)", RegexOptions.CultureInvariant)]
    private static partial Regex ParameterToken();
}
