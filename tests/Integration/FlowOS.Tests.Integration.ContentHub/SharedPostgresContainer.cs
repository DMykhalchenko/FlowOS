using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace FlowOS.Tests.Integration.ContentHub;

// flowos-ops#1067 — one Postgres CONTAINER shared by every class in this project's collection,
// the same fixture the Migrations project already uses. Before this, each RequiresContainer class
// here owned its own PostgreSqlContainer field, and xUnit re-instantiates a test class per [Fact]
// unless it is IClassFixture/ICollectionFixture — so a class with three facts paid three container
// boots, not one.
//
// What does NOT change: every class instance still gets a fresh, empty, private DATABASE (a
// GUID-suffixed name generated once per instance, i.e. once per [Fact], exactly as a dedicated
// container gave it), so no test's isolation assumption moves. Only the container's own boot
// (image check, process start, teardown) is paid once for the collection instead of once per fact.
public sealed class SharedPostgresContainer : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("flowos_contenthub_shared")
        .WithUsername("test")
        .WithPassword("test")
        .Build();

    public Task InitializeAsync() => _postgres.StartAsync();
    public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();

    // Postgres has no `CREATE DATABASE IF NOT EXISTS`, so check first — defensive rather than
    // load-bearing today, since every caller names its database with a fresh GUID, but a name
    // collision must fail loudly rather than silently reuse another fact's data.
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
}

// xUnit discovers a [CollectionDefinition] only in the assembly that declares it — same reason
// FlowOS.Tests.Integration.Migrations declares its own rather than sharing one from a test kit.
[CollectionDefinition(Name)]
public sealed class ContentHubPostgresCollection : ICollectionFixture<SharedPostgresContainer>
{
    public const string Name = "contenthub-postgres";
}
