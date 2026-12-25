using System.Collections.Concurrent;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace FlowOS.Tests.TestKit;

// #4236 — the ONE Postgres container fixture every integration-test project builds on, instead of each
// rolling its own PostgreSqlBuilder call. Before this, nine call sites created a container each: three
// were copies of this exact class (Migrations, Payments.Domain, ContentHub — one project's schema-drift
// risk apart), three held a PostgreSqlContainer as a private field so xUnit re-created one per [Fact]
// (ScheduleCreateEndpointTests, PaymentWebhookEndpointTests, PublicSurfaceExistenceMiddlewareTests), and
// three more (ScenarioWorld, OutboxFixture, RespawnHelperIntegrationTests) each stood up their own.
// Measured live while CI was running: 3-6 containers simultaneously, at 1-3s and 50-100MB each — and
// since Ryuk is disabled here (flowos-ops#1065), a run that gets KILLED strands whatever it had open.
//
// `.WithReuse(true)` is what turns "nine call sites" into "one container": Testcontainers hashes the
// container's own CREATE parameters (image, env, ports) and, if a running container already carries a
// matching hash label, attaches to it instead of starting a new one — across PROCESSES, which is what
// integration tests actually are (`dotnet test` on the solution runs each test project as its own
// testhost). That only works if every caller builds with IDENTICAL parameters, which is the other reason
// this is ONE class instead of nine near-identical ones: a caller that changed so much as the database
// name would hash differently and defeat the whole point silently.
//
// What a reused container means for disposal: see this class's own DisposeAsync — Testcontainers'
// reuse does NOT make dispose a no-op on its own, so this fixture enforces that itself. The physical
// container outlives any one caller (class, test project, or run) and is picked up by the next one that
// asks for this exact hash; it still gets torn down eventually by ordinary container GC on the node.
// This fixture makes that GC's job "at most one stray container" instead of "at most six".
public sealed class SharedPostgresContainer : IAsyncLifetime
{
    // #4236 live finding: `.WithReuse(true)` matches on a label Testcontainers attaches AFTER it
    // creates the container — it does not itself make "does one already exist?" and "create it" one
    // atomic step. When several test PROJECTS (separate processes) call StartAsync at close to the same
    // moment, every one of them can see "no matching container yet" and each creates its own, all
    // carrying the identical reuse-hash label. The NEXT reuse lookup — by any process, including an
    // unrelated one started afterwards — then finds more than one match and Testcontainers throws
    // (`DockerContainer.UnsafeCreateAsync` calls `.SingleOrDefault()` on the match set), which is
    // exactly what a full-solution `dotnet test --filter Category=RequiresContainer` run reproduced:
    // peak container count dropped from 5 to 3, but every RequiresContainer suite failed with
    // "Sequence contains more than one element" instead of running.
    //
    // A file lock held only around the StartAsync call serialises "check, then create" ACROSS
    // processes the same way it would across threads — the second process to arrive blocks until the
    // first has finished, and by then Testcontainers' own lookup sees the one container the first
    // process already created (or reused). FileShare.None is enforced via the OS's advisory file lock
    // on both Windows and Linux, so this needs no named-mutex platform handling.
    private static readonly string LockPath = Path.Combine(Path.GetTempPath(), "flowos-shared-postgres-container.lock");

    // flowos-ops#1995/#1996 — this container is SHARED, via .WithReuse(true) below, not only across the
    // ~9 call sites within one `dotnet test` run but across every CONCURRENT CI pipeline on the same
    // build node: Testcontainers' reuse hash is computed from the container's create parameters (image,
    // env, command), not from which process or PR asked for it, so two PRs' test runs overlapping on
    // `zenbook` attach to the very same physical Postgres server. The stock `postgres:16-alpine` image
    // defaults to `max_connections=100`, and every one of those ~9 call sites opens its own Npgsql pool
    // (a fresh pool per distinct GUID-suffixed database name, each able to grow to Npgsql's own default
    // of 100 connections) — one project's migrations plus a couple of concurrent PR pipelines exhausts
    // 100 server-side slots quickly, and the failure looks like an unrelated test in an unrelated project
    // (`53300: sorry, too many clients already`) because from Postgres's side, it is one server being
    // asked for too much, not any one caller doing anything wrong.
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:16-alpine")
        .WithDatabase("flowos_shared_test")
        .WithUsername("test")
        .WithPassword("test")
        .WithCommand("-c", "max_connections=300")
        .WithReuse(true)
        .Build();

    public async ValueTask InitializeAsync()
    {
        await using var lockStream = await AcquireCrossProcessLockAsync().ConfigureAwait(false);
        await _postgres.StartAsync().ConfigureAwait(false);
    }

    private static async Task<FileStream> AcquireCrossProcessLockAsync()
    {
        while (true)
        {
            try
            {
                return new FileStream(LockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException)
            {
                await Task.Delay(200).ConfigureAwait(false);
            }
        }
    }

    // #4236 live finding: `.WithReuse(true)` does NOT make Testcontainers' own DisposeAsync a no-op —
    // measured directly (`podman ps -a` showed the shared container `Exited` seconds after one caller's
    // dispose ran). Reuse only suppresses removal, not stop. Since this container is shared by every
    // OTHER caller currently mid-test — other classes in this same process, and other test PROJECTS
    // entirely — one caller's normal dispose was stopping it out from under everyone else: the first
    // full-solution run after this fixture shipped turned "Sequence contains more than one element"
    // (the earlier race, fixed by the lock above) straight into "Connection refused" once the race was
    // fixed, because Migrations/Payments.Domain/ContentHub (one fixture instance for their WHOLE
    // project, disposed once at the very end) passed clean while TestKit/Outbox/Web — which construct
    // and dispose a SharedPostgresContainer per class or per [Fact] — failed nearly every test.
    // No caller can know whether it is the last one using the shared container, so none of them may
    // stop it: the CONTAINER is intentionally never stopped here. The container outlives the whole
    // test run and is cleaned up externally (ordinary container GC on the node) — the same accepted
    // trade-off the class remarks above already describe for reuse in general.
    //
    // What is NOT accepted: the DATABASES this instance created on that container. A GUID-suffixed
    // per-test/per-class database used to be free — the whole container, databases and all, was
    // deleted on dispose. Once dispose stopped touching the container, nothing dropped them either,
    // and they are pure accumulation: Zenbook measured 102 GUID databases / 820MB on one host after a
    // 6h container uptime, growing forever since the running container is invisible to `podman prune`
    // and Ryuk is disabled (flowos-ops#1065). Unlike the container, a database is safe to drop from
    // ANY caller that created it — dropping one never affects a sibling's database on the same server,
    // so each instance tracks and drops only what IT created, exactly like closing a file you opened
    // rather than the process that opened it.
    public async ValueTask DisposeAsync()
    {
        foreach (var databaseName in _createdDatabases)
            await DropDatabaseAsync(databaseName).ConfigureAwait(false);
    }

    // Every database name this instance has created via EnsureDatabaseAsync — dropped in DisposeAsync
    // above. ConcurrentBag rather than a plain List: an ICollectionFixture instance (Migrations,
    // Payments.Domain, ContentHub) is shared by every test class in its collection, and while xUnit
    // runs classes within one collection sequentially by default, nothing here depends on that staying
    // true.
    private readonly ConcurrentBag<string> _createdDatabases = new();

    // Postgres has no `CREATE DATABASE IF NOT EXISTS`, so check first — defensive rather than load-
    // bearing today, since every caller names its database with a fresh GUID, but a name collision must
    // fail loudly (a stale duplicate database silently reusing another test's data) rather than silently
    // reusing whatever is there.
    public async Task EnsureDatabaseAsync(string databaseName)
    {
        await using var conn = await OpenAdminConnectionAsync().ConfigureAwait(false);

        await using var check = conn.CreateCommand();
        check.CommandText = "SELECT 1 FROM pg_database WHERE datname = $1";
        check.Parameters.AddWithValue(databaseName);
        if (await check.ExecuteScalarAsync() is null)
        {
            await using var create = conn.CreateCommand();
            create.CommandText = $"CREATE DATABASE \"{databaseName}\"";
            await create.ExecuteNonQueryAsync();
        }

        // Added on BOTH branches above, not only the create path — this instance tracks every
        // database it has ENSURED, not only what it created, so a future caller that ensures a
        // STABLE (non-GUID) name will find it dropped at this instance's dispose even though it
        // merely opened it rather than created it. Every caller today uses a fresh GUID, where the
        // distinction is invisible; the first stable-name caller is where it stops being invisible
        // (Zenbook, review of #4236).
        _createdDatabases.Add(databaseName);
    }

    // flowos-ops#2537 — migrating a module set into an empty database is the dominant cost of an integration run:
    // ~230 migrations (~6.5 s on a developer machine, more on a loaded node) for ScenarioWorld, a similar set for
    // each of the 76 OutboxFixture classes and a Platform-only run for each of the Privacy classes — about 130
    // identical migrations of the same schema per run. A database that is ALREADY migrated is a byte copy away:
    // the first caller in this process for a given key migrates a TEMPLATE database, every caller (that one
    // included) then gets its own database as `CREATE DATABASE … TEMPLATE …`, which carries the schema AND the
    // migrations-history rows, so a later `MigrateAsync` on the clone has nothing to apply. Tests that exist to
    // exercise migrations themselves (Integration.Migrations, the *ResolvedByMigration tests) keep
    // EnsureDatabaseAsync and migrate for real.
    //
    // One template per (server, key) PER PROCESS, not shared between test projects: each project is its own
    // testhost, and sharing would need a cross-process protocol for "who migrated, with which migrations" that
    // a stale template could silently get wrong. A process-private template is dropped when the process exits,
    // so it does not accumulate on the reused container (the accumulation DisposeAsync above exists to stop).
    //
    // The key names a migration SET. Two callers that pass the same key must run the same migrations — a key
    // reused for a different set would hand one of them a schema it did not ask for.
    private static readonly ConcurrentDictionary<string, Lazy<Task<string>>> Templates = new();

    public async Task EnsureDatabaseFromTemplateAsync(string databaseName, string templateKey, Func<string, Task> migrate)
    {
        var template = await Templates.GetOrAdd(
            $"{BaseConnectionString}|{templateKey}",
            _ => new Lazy<Task<string>>(() => CreateTemplateAsync(templateKey, migrate))).Value.ConfigureAwait(false);

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var conn = await OpenAdminConnectionAsync().ConfigureAwait(false);
                await using var create = conn.CreateCommand();
                create.CommandText = $"CREATE DATABASE \"{databaseName}\" TEMPLATE \"{template}\"";
                await create.ExecuteNonQueryAsync().ConfigureAwait(false);
                break;
            }
            // 55006 object_in_use: a connection to the template is still open (its pool had not yet let it go).
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ObjectInUse && attempt < 20)
            {
                await Task.Delay(250).ConfigureAwait(false);
            }
        }

        _createdDatabases.Add(databaseName);
    }

    private async Task<string> CreateTemplateAsync(string templateKey, Func<string, Task> migrate)
    {
        var template = "flowos_tmpl_" + templateKey + "_" + Guid.NewGuid().ToString("N");
        await using (var conn = await OpenAdminConnectionAsync().ConfigureAwait(false))
        {
            await using var create = conn.CreateCommand();
            create.CommandText = $"CREATE DATABASE \"{template}\"";
            await create.ExecuteNonQueryAsync().ConfigureAwait(false);
        }

        // Dropped by the process, not by this instance: other instances in this process clone from it for as
        // long as the process runs. Not added to _createdDatabases for the same reason.
        var adminConnectionString = BaseConnectionString;
        AppDomain.CurrentDomain.ProcessExit += (_, _) => DropTemplate(adminConnectionString, template);

        var templateConnectionString = GetConnectionString(template);
        await migrate(templateConnectionString).ConfigureAwait(false);

        // CREATE DATABASE … TEMPLATE refuses while ANY session is connected to the template.
        using var pooled = new NpgsqlConnection(templateConnectionString);
        NpgsqlConnection.ClearPool(pooled);
        return template;
    }

    private static void DropTemplate(string adminConnectionString, string template)
    {
        try
        {
            using var conn = new NpgsqlConnection(adminConnectionString);
            conn.Open();
            using var drop = conn.CreateCommand();
            drop.CommandText = $"DROP DATABASE IF EXISTS \"{template}\" WITH (FORCE)";
            drop.ExecuteNonQuery();
        }
        catch (NpgsqlException)
        {
            // The process is exiting; a template left behind is the same kind of straggler a killed run leaves.
        }
    }

    // WITH (FORCE) (Postgres 13+, and this fixture is pinned to postgres:16-alpine) disconnects any
    // lingering session on the target database before dropping it, rather than failing outright —
    // appropriate here because these are ephemeral test-only databases and a connection-pool straggler
    // must not leave one stranded forever. IF EXISTS: a database this instance created but a caller's
    // own test failure left half-migrated, or that a peer already dropped, is not a dispose-time error.
    private async Task DropDatabaseAsync(string databaseName)
    {
        await using var conn = await OpenAdminConnectionAsync().ConfigureAwait(false);

        await using var drop = conn.CreateCommand();
        drop.CommandText = $"DROP DATABASE IF EXISTS \"{databaseName}\" WITH (FORCE)";
        await drop.ExecuteNonQueryAsync();
    }

    // #7726 — on the CI node the first connection of a fixture intermittently dies with
    // `Failed to connect to 127.0.0.1:<port>` / `Timeout during connection attempt` while the container is
    // up and its own log shows nothing: the failure is in front of Postgres (rootless port forwarding on a
    // node whose load average reached 3x its cores), so a short bounded retry rides it out where one
    // attempt does not. The cause itself is not established; this bounds the symptom, it does not name it.
    private const int ConnectAttempts = 4;

    private async Task<NpgsqlConnection> OpenAdminConnectionAsync()
    {
        for (var attempt = 1; ; attempt++)
        {
            var conn = new NpgsqlConnection(BaseConnectionString);
            try
            {
                await conn.OpenAsync().ConfigureAwait(false);
                return conn;
            }
            catch (NpgsqlException) when (attempt < ConnectAttempts)
            {
                await conn.DisposeAsync().ConfigureAwait(false);
                await Task.Delay(TimeSpan.FromSeconds(attempt)).ConfigureAwait(false);
            }
        }
    }

    public string GetConnectionString(string databaseName)
        => new NpgsqlConnectionStringBuilder(BaseConnectionString) { Database = databaseName }.ConnectionString;

    // Base connection string is the plain server-level string handed to Testcontainers' own admin
    // database — used only where a caller needs to build several database-scoped strings itself rather
    // than going through GetConnectionString one at a time (see MigrationSmokeTests).
    //
    // FlowOS#7276: every GUID-named database gets its own Npgsql pool, and a pool keeps one idle
    // connection for Npgsql's default 300s idle lifetime — so a single project held 74-81 server
    // connections at its peak (one per database, not per concurrent test) and a few projects or PR
    // pipelines sharing this server reached max_connections (53300). Capping MaxPoolSize does not help
    // (measured: 79 vs 74); pruning idle connections after 2s does (measured peak 21, same 78 tests).
    public string BaseConnectionString => new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString())
    {
        ConnectionIdleLifetime = 2,
        ConnectionPruningInterval = 1,
        Timeout = 45,
    }.ConnectionString;
}
