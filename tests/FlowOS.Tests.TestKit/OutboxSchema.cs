using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using Microsoft.EntityFrameworkCore;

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
    public static async Task EnsureCreatedAsync(string connectionString, CancellationToken cancellationToken = default)
    {
        await using var owner = new OutboxOwnerContext(
            new DbContextOptionsBuilder<OutboxOwnerContext>().UseNpgsql(connectionString).Options);

        await owner.Database.EnsureCreatedAsync(cancellationToken).ConfigureAwait(false);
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
