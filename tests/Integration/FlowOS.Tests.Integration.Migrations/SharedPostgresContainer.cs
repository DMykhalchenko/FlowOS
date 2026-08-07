using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// flowos-ops#1067 — one Postgres CONTAINER shared by every class in this project's collection.
// Before this, each of the 16 `RequiresContainer` classes here owned its own `PostgreSqlContainer`
// field, and xUnit re-instantiates a test class per [Fact] unless it's IClassFixture/ICollectionFixture
// — so a class with three facts paid three container boots, not one. MigrationSmokeTests alone already
// showed the fix: it hands every [Fact] its own logical DATABASE on ONE shared server
// (`Options<T>(dbName)`) rather than its own container. This fixture generalises that trick to the
// whole project instead of leaving it as one file's local pattern.
//
// What does NOT change: every class still gets a fresh, empty, private database — `EnsureDatabaseAsync`
// is called with a GUID-suffixed name generated once per class instance (i.e. once per [Fact], same as
// today), so no test's assertions or isolation assumptions move. Only the container's own boot
// (image check, process start, teardown) is paid once for the whole collection instead of once per fact.
public sealed class SharedPostgresContainer : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("flowos_migrations_shared")
        .WithUsername("test")
        .WithPassword("test")
        .Build();

    public Task InitializeAsync() => _postgres.StartAsync();
    public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();

    // Postgres has no `CREATE DATABASE IF NOT EXISTS`, so check first — defensive rather than load-
    // bearing today, since every caller names its database with a fresh GUID, but a name collision must
    // fail loudly (a stale duplicate database silently reusing another fact's data) rather than
    // silently reusing whatever is there.
    public async Task EnsureDatabaseAsync(string databaseName)
    {
        await using var conn = new NpgsqlConnection(_postgres.GetConnectionString());
        await conn.OpenAsync();

        await using var check = conn.CreateCommand();
        check.CommandText = "SELECT 1 FROM pg_database WHERE datname = $1";
        check.Parameters.AddWithValue(databaseName);
        if (await check.ExecuteScalarAsync() is not null) return;

        await using var create = conn.CreateCommand();
        create.CommandText = $"CREATE DATABASE \"{databaseName}\"";
        await create.ExecuteNonQueryAsync();
    }

    public string GetConnectionString(string databaseName)
        => new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString()) { Database = databaseName }.ConnectionString;

    // Base connection string is the plain server-level string handed to Testcontainers' own admin
    // database — used only where a caller (MigrationSmokeTests) needs to build several database-scoped
    // strings itself rather than going through GetConnectionString one at a time.
    public string BaseConnectionString => _postgres.GetConnectionString();
}

// xUnit discovers a [CollectionDefinition] only in the assembly that declares it — same reason
// FlowOS.Tests.Integration.Web/ScenarioCollection.cs exists per-assembly rather than once in a shared kit.
[CollectionDefinition(Name)]
public sealed class MigrationsPostgresCollection : ICollectionFixture<SharedPostgresContainer>
{
    public const string Name = "migrations-postgres";
}
