using FlowOS.Tests.TestKit;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace FlowOS.Tests.Integration.TestKit;

[Trait("Category", "RequiresContainer")]
public sealed class RespawnHelperIntegrationTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .Build();

    public Task InitializeAsync() => _postgres.StartAsync();

    public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();

    [Fact]
    public async Task ResetAsync_TruncatesFlowOsSchemaData_KeepsMigrationsHistory()
    {
        var cs = _postgres.GetConnectionString();

        await Exec(cs, """
            CREATE SCHEMA content_hub;
            CREATE TABLE content_hub.content_pages (id int primary key);
            INSERT INTO content_hub.content_pages VALUES (1), (2);
            CREATE TABLE "__EFMigrationsHistory" ("MigrationId" varchar(150) primary key, "ProductVersion" varchar(32));
            INSERT INTO "__EFMigrationsHistory" VALUES ('m1', '10.0.0');
            """);

        var respawner = await RespawnHelper.CreateAsync(cs);
        await RespawnHelper.ResetAsync(cs, respawner);

        Assert.Equal(0L, await Scalar(cs, "SELECT COUNT(*) FROM content_hub.content_pages;"));
        // Migrations history is preserved so the schema need not be re-created.
        Assert.Equal(1L, await Scalar(cs, "SELECT COUNT(*) FROM \"__EFMigrationsHistory\";"));
    }

    private static async Task Exec(string connectionString, string sql)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<long> Scalar(string connectionString, string sql)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        return (long)(await cmd.ExecuteScalarAsync())!;
    }
}
