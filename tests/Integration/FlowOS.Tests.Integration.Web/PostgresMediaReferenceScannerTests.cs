// SPDX-License-Identifier: Apache-2.0
using FlowOS.Tests.TestKit;
using FlowOS.Web.Media;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #12136 — the orphan sweep deletes a p. file only when no stored row names it, so the scan must find a key wherever
// and however it is written: raw, inside a /media/ URL, in JSON, in an array, in upper case, in any database the
// app is configured with. A key it misses is a live file deleted.
[Trait("Category", "RequiresContainer")]
public sealed class PostgresMediaReferenceScannerTests : IAsyncLifetime
{
    private static readonly string RawKey = Key();
    private static readonly string UrlKey = Key();
    private static readonly string JsonKey = Key();
    private static readonly string ArrayKey = Key();
    private static readonly string UpperKey = Key();
    private static readonly string VarcharKey = Key();
    private static readonly string SecondDatabaseKey = Key();

    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _first = "flowos_media_scan_a_" + Guid.NewGuid().ToString("N");
    private readonly string _second = "flowos_media_scan_b_" + Guid.NewGuid().ToString("N");

    public async Task InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(_first);
        await _postgres.EnsureDatabaseAsync(_second);

        await ExecuteAsync(_first, $$"""
            create schema platform;
            create table platform.users (id int, avatar_ref text, nick varchar(200), payload jsonb, photos text[], blob bytea, n int);
            insert into platform.users values
              (1, '{{RawKey}}', '{{VarcharKey}}', '{"og": "/media/{{JsonKey}}"}', array['{{ArrayKey}}'], 'x', 3),
              (2, null, null, null, null, null, null);
            create schema content;
            create table content.pages (id int, body text);
            insert into content.pages values (1, 'see <img src="/media/{{UrlKey}}"> and {{UpperKey.ToUpperInvariant()}}');
            insert into content.pages values (2, 't.{{Guid.NewGuid():N}}.{{Guid.NewGuid():N}} and p.short.key');
            """);
        await ExecuteAsync(_second, $"""
            create table public.links (url varchar(500));
            insert into public.links values ('https://app/media/{SecondDatabaseKey}?v=1');
            """);
    }

    public Task DisposeAsync() => _postgres.DisposeAsync();

    [Fact]
    public async Task FindsEveryKey_WhereverAndHoweverItIsWritten_AcrossEveryConfiguredDatabase()
    {
        var found = await Scanner().FindReferencedKeysAsync("p.", CancellationToken.None);

        Assert.Equal(
            new[] { RawKey, UrlKey, JsonKey, ArrayKey, UpperKey, VarcharKey, SecondDatabaseKey }.Order(),
            found.Keys.Order());
        Assert.Equal($"{_first}:platform.users.avatar_ref", found[RawKey]);
        Assert.Equal($"{_second}:public.links.url", found[SecondDatabaseKey]);
    }

    [Fact]
    public void Databases_AreDistinct_WhenSeveralModuleStringsNameTheSameOne()
    {
        var databases = PostgresMediaReferenceScanner.Databases(Configuration());

        Assert.Equal(new[] { _first, _second }.Order(), databases.Select(d => d.Name).Order());
    }

    [Fact]
    public async Task AnUnreachableDatabase_FailsTheScan_RatherThanReportingItsKeysAsUnreferenced()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Platform"] = _postgres.GetConnectionString(_first),
            ["ConnectionStrings:Integrations"] = _postgres.GetConnectionString("flowos_media_scan_missing_" + Guid.NewGuid().ToString("N")),
        }).Build();

        await Assert.ThrowsAnyAsync<NpgsqlException>(() =>
            new PostgresMediaReferenceScanner(configuration, NullLogger<PostgresMediaReferenceScanner>.Instance)
                .FindReferencedKeysAsync("p.", CancellationToken.None));
    }

    private PostgresMediaReferenceScanner Scanner() =>
        new(Configuration(), NullLogger<PostgresMediaReferenceScanner>.Instance);

    // Three module strings, two of them the same database (the fallback to Platform), and one empty.
    private IConfiguration Configuration() => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["ConnectionStrings:Platform"] = _postgres.GetConnectionString(_first),
        ["ConnectionStrings:Booking"] = _postgres.GetConnectionString(_first),
        ["ConnectionStrings:Integrations"] = _postgres.GetConnectionString(_second),
        ["ConnectionStrings:Shop"] = "",
    }).Build();

    private async Task ExecuteAsync(string database, string sql)
    {
        await using var connection = new NpgsqlConnection(_postgres.GetConnectionString(database));
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    private static string Key() => $"p.{Guid.NewGuid():N}.{Guid.NewGuid():N}";
}
