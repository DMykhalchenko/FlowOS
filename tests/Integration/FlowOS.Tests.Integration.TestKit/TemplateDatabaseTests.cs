using FlowOS.Tests.TestKit;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.TestKit;

// flowos-ops#2537 — SharedPostgresContainer.EnsureDatabaseFromTemplateAsync: a database migrated once per process
// and cloned for every caller. Each test uses its own key, because the template registry is per process and a key
// shared between tests would make one test's migration the other's.
[Trait("Category", "RequiresContainer")]
public sealed class TemplateDatabaseTests
{
    [Fact]
    public async Task EveryCloneCarriesTheMigratedSchemaAndHistory_AndTheMigrationRunsOnce()
    {
        var key = "t_" + Guid.NewGuid().ToString("N");
        var runs = 0;
        var postgres = new SharedPostgresContainer();
        await postgres.InitializeAsync();
        try
        {
            var names = new[] { NewName(), NewName(), NewName() };
            foreach (var name in names)
                await postgres.EnsureDatabaseFromTemplateAsync(name, key, cs => Migrate(cs, () => Interlocked.Increment(ref runs)));

            Assert.Equal(1, runs);
            foreach (var name in names)
            {
                var cs = postgres.GetConnectionString(name);
                Assert.Equal(1L, await Scalar(cs, "SELECT COUNT(*) FROM widgets;"));
                Assert.Equal(1L, await Scalar(cs, "SELECT COUNT(*) FROM \"__EFMigrationsHistory\";"));
            }
        }
        finally
        {
            await postgres.DisposeAsync();
        }
    }

    [Fact]
    public async Task ClonesAreIsolatedFromEachOther()
    {
        var key = "t_" + Guid.NewGuid().ToString("N");
        var postgres = new SharedPostgresContainer();
        await postgres.InitializeAsync();
        try
        {
            var a = NewName();
            var b = NewName();
            await postgres.EnsureDatabaseFromTemplateAsync(a, key, cs => Migrate(cs, () => { }));
            await postgres.EnsureDatabaseFromTemplateAsync(b, key, cs => Migrate(cs, () => { }));

            await Exec(postgres.GetConnectionString(a), "INSERT INTO widgets VALUES (2), (3);");

            Assert.Equal(3L, await Scalar(postgres.GetConnectionString(a), "SELECT COUNT(*) FROM widgets;"));
            Assert.Equal(1L, await Scalar(postgres.GetConnectionString(b), "SELECT COUNT(*) FROM widgets;"));
        }
        finally
        {
            await postgres.DisposeAsync();
        }
    }

    [Fact]
    public async Task ConcurrentCallersFromSeparateInstancesShareOneTemplate()
    {
        var key = "t_" + Guid.NewGuid().ToString("N");
        var runs = 0;
        var instances = Enumerable.Range(0, 8).Select(_ => new SharedPostgresContainer()).ToArray();
        try
        {
            await Task.WhenAll(instances.Select(i => i.InitializeAsync().AsTask()));

            var names = instances.Select(_ => NewName()).ToArray();
            await Task.WhenAll(instances.Select((instance, index) =>
                instance.EnsureDatabaseFromTemplateAsync(names[index], key, cs => Migrate(cs, () => Interlocked.Increment(ref runs)))));

            Assert.Equal(1, runs);
            for (var i = 0; i < instances.Length; i++)
                Assert.Equal(1L, await Scalar(instances[i].GetConnectionString(names[i]), "SELECT COUNT(*) FROM widgets;"));
        }
        finally
        {
            foreach (var instance in instances)
                await instance.DisposeAsync();
        }
    }

    private static string NewName() => "flowos_template_test_" + Guid.NewGuid().ToString("N");

    private static async Task Migrate(string connectionString, Action onRun)
    {
        onRun();
        await Exec(connectionString, """
            CREATE TABLE widgets (id int primary key);
            INSERT INTO widgets VALUES (1);
            CREATE TABLE "__EFMigrationsHistory" ("MigrationId" varchar(150) primary key, "ProductVersion" varchar(32));
            INSERT INTO "__EFMigrationsHistory" VALUES ('m1', '10.0.0');
            """);
    }

    private static async Task Exec(string cs, string sql)
    {
        await using var conn = new NpgsqlConnection(cs);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<long> Scalar(string cs, string sql)
    {
        await using var conn = new NpgsqlConnection(cs);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }
}
