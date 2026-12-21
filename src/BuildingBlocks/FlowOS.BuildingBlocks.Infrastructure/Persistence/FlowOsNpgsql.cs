// SPDX-License-Identifier: Apache-2.0
using System.Collections.Concurrent;
using Npgsql;

namespace FlowOS.BuildingBlocks.Infrastructure.Persistence;

/// <summary>
/// net11 task D-2 (#11858) — the Npgsql data source behind every EF context carries an explicit name, so the <c>pool.name</c> label of its
/// metrics is the same on every host and in every release instead of whatever the library derives from the connection string.
/// One data source per connection string for the whole process, which is also what each context got before from the provider's own cache:
/// 23 contexts on the same string still share one pool.
/// </summary>
public static class FlowOsNpgsql
{
    public const string NamePrefix = "flowos-";

    private static readonly ConcurrentDictionary<string, NpgsqlDataSource> Sources = new(StringComparer.Ordinal);

    // The database, never anything else of the string: a host, a user or a password must not reach a metric label.
    public static string NameFor(string connectionString)
    {
        var database = new NpgsqlConnectionStringBuilder(connectionString).Database;
        return NamePrefix + (string.IsNullOrWhiteSpace(database) ? "default" : database);
    }

    public static NpgsqlDataSource DataSource(string connectionString) =>
        Sources.GetOrAdd(connectionString, static cs =>
        {
            var builder = new NpgsqlDataSourceBuilder(cs) { Name = NameFor(cs) };
            return builder.Build();
        });
}
