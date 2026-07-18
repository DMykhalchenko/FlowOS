using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

namespace FlowOS.Tests.TestKit;

// Creates the domain-event outbox table in a test database (#2579).
//
// Since #2550 the outbox interceptor is registered OPEN-GENERIC and so attaches to EVERY DbContext —
// deliberately, so that no context can silently skip the drain. The consequence is easy to miss: any
// SaveChanges that persists an aggregate raising a domain event now also INSERTs into
// `flowos.outbox_messages`, in the same transaction. A fixture that migrates only its own module's
// context builds a database where that table does not exist, and every such write dies with
//
//     42P01: relation "flowos.outbox_messages" does not exist
//
// — which reads like the module under test is broken, and is not. Four payment-webhook tests failed
// that way and turned main red, accused of breaking webhook idempotency they had not touched.
//
// In production the table is there because PlatformDbContext's migration owns it (every other context
// maps it with ExcludeFromMigrations, so 16 contexts do not each try to create it). A test database
// that provisions half of that arrangement is a test database that diverges from production. This puts
// the table where the interceptor already assumes it is, from ONE call, so a fixture cannot get it
// half-right — the same reason the interceptor itself is registered once rather than sixteen times.
public static class OutboxSchema
{
    // Call AFTER the world's migrations have run — one rule, whatever modules the world contains (#2995).
    //
    // The rule used to be the opposite, and CONDITIONAL, which is why it went wrong the first time two
    // modules met. `Database.EnsureCreated()` builds tables only when it also creates the DATABASE; on a
    // database that already has a schema it silently does nothing. So the call had to come FIRST — and a
    // world that includes Platform then broke, because PlatformDbContext owns this table's DDL
    // (`AddOutbox(ownsMigration: true)`) and its migration hit `42P07: relation already exists`. One
    // line, two opposite failures, each invisible from the other world's point of view.
    //
    // Merely moving the call later would have been worse, not better: the narrow world would have got no
    // table at all and failed with a quiet 42P01 instead of a loud 42P07. Verified on a live database
    // rather than assumed — `EnsureCreated` on a pre-existing database created nothing, while
    // `IRelationalDatabaseCreator.CreateTables()` created into one just fine.
    //
    // Hence: ask whether the table is there, and build it only if it is not. A world with Platform finds
    // it (its migration made it) and does nothing; a world without finds nothing and gets it from the
    // owner's own model — still not hand-written DDL, so the columns and keys stay the ones production
    // builds. The trap is not documented, it is gone.
    public static async Task EnsureCreatedAsync(string connectionString, CancellationToken cancellationToken = default)
    {
        await using var owner = new OutboxOwnerContext(
            new DbContextOptionsBuilder<OutboxOwnerContext>().UseNpgsql(connectionString).Options);

        var creator = owner.Database.GetService<IRelationalDatabaseCreator>();

        // No database at all yet (a fixture that starts a bare container): the full create does both.
        if (!await creator.ExistsAsync(cancellationToken).ConfigureAwait(false))
        {
            await creator.CreateAsync(cancellationToken).ConfigureAwait(false);
            await creator.CreateTablesAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        if (await OutboxTableExistsAsync(owner, cancellationToken).ConfigureAwait(false)) return;

        await creator.CreateTablesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<bool> OutboxTableExistsAsync(DbContext owner, CancellationToken cancellationToken)
    {
        var connection = owner.Database.GetDbConnection();
        await owner.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT to_regclass('flowos.outbox_messages') IS NOT NULL";
            var result = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            return result is true;
        }
        finally
        {
            await owner.Database.CloseConnectionAsync().ConfigureAwait(false);
        }
    }

    // Stands up the table exactly as its owner does in production, rather than hand-writing the DDL —
    // so the column types and keys the tests run against are the ones the application actually builds.
    private sealed class OutboxOwnerContext : DbContext
    {
        public OutboxOwnerContext(DbContextOptions<OutboxOwnerContext> options) : base(options) { }

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);
            builder.AddOutbox(ownsMigration: true);
        }
    }
}
