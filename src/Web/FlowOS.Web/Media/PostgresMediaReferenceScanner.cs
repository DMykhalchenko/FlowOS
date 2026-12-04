// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Npgsql;

namespace FlowOS.Web.Media;

/// <summary>
/// Reads every text, JSON and text-array column of every database the app is configured with and collects the media
/// keys of one scope written anywhere in them (#12136). Each module may have its own connection string or fall back to
/// <c>Platform</c>, so the databases are the DISTINCT ones the configured strings name. Lives in the composition root
/// for the same reason as <see cref="ProCutoverGrandfatherBackfill"/>: only this layer may read every schema.
/// </summary>
internal sealed partial class PostgresMediaReferenceScanner(IConfiguration configuration, ILogger<PostgresMediaReferenceScanner> logger)
    : IMediaReferenceScanner
{
    private const int CommandTimeoutSeconds = 1800;

    // One read-only statement per database. Every text, JSON and text-array column of every table is searched; the
    // per-column query is built ON THE SERVER with format('%I') quoting and run through query_to_xml, so no SQL text
    // is assembled here from catalogue data.
    private const string ScanSql = """
        select c.table_schema || '.' || c.table_name || '.' || c.column_name as place, lower(k.key::text) as key
        from information_schema.columns c
        join information_schema.tables t on t.table_schema = c.table_schema and t.table_name = c.table_name
        cross join lateral unnest(xpath('/table/row/k/text()', query_to_xml(
            format('select distinct m[1] as k from %I.%I x cross join lateral regexp_matches(x.%I::text, %L, ''gi'') m',
                   c.table_schema, c.table_name, c.column_name, @pattern),
            false, false, ''))) as k(key)
        where t.table_type = 'BASE TABLE'
          and c.table_schema not in ('pg_catalog', 'information_schema')
          and c.table_schema not like 'pg\_%'
          and (c.data_type in ('text', 'character varying', 'character', 'json', 'jsonb')
               or (c.data_type = 'ARRAY' and c.udt_name in ('_text', '_varchar', '_bpchar', '_json', '_jsonb')))
        order by 1, 2
        """;

    public async Task<IReadOnlyDictionary<string, string>> FindReferencedKeysAsync(string keyPrefix, CancellationToken cancellationToken)
    {
        if (!ScopePrefix().IsMatch(keyPrefix))
            throw new ArgumentException("media.sweep_prefix_invalid", nameof(keyPrefix));

        // The key is {scope}.{owner:N}.{random:N}; a URL or a JSON string around it does not matter to the match.
        var pattern = $"({keyPrefix[0]}\\.[0-9a-f]{{32}}\\.[0-9a-f]{{32}})";
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (database, connectionString) in Databases(configuration))
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var scan = new NpgsqlCommand(ScanSql, connection) { CommandTimeout = CommandTimeoutSeconds };
            scan.Parameters.AddWithValue("pattern", pattern);
            await using var reader = await scan.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            var keys = 0;
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                keys++;
                found.TryAdd(reader.GetString(1), $"{database}:{reader.GetString(0)}");
            }

            logger.LogInformation("Media reference scan of {Database}: {Keys} references found", database, keys);
        }

        return found;
    }

    internal static IReadOnlyList<(string Name, string ConnectionString)> Databases(IConfiguration configuration)
    {
        // Distinct by server AND database; only the database name is reported, so no host reaches a response or a log.
        var databases = new SortedDictionary<string, (string Name, string ConnectionString)>(StringComparer.Ordinal);
        foreach (var entry in configuration.GetSection("ConnectionStrings").GetChildren())
        {
            if (string.IsNullOrWhiteSpace(entry.Value))
                continue;

            var builder = new NpgsqlConnectionStringBuilder(entry.Value);
            var identity = $"{builder.Host}:{builder.Port}/{builder.Database}".ToLowerInvariant();
            databases.TryAdd(identity, (builder.Database ?? entry.Key, entry.Value));
        }

        return [.. databases.Values];
    }

    private static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    [GeneratedRegex(@"^[a-z]\.$")]
    private static partial Regex ScopePrefix();
}
