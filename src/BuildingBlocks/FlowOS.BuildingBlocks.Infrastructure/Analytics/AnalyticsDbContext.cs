// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.BuildingBlocks.Infrastructure.Analytics;

// Reads flowos.outbox_messages (mapped, not migrated — PlatformDbContext owns that table) and owns the
// migration for its own rollup tables. Belongs to no module, same reasoning as OutboxDbContext: the
// projector reads across every tenant and every event type, which is not a bounded context's business.
public sealed class AnalyticsDbContext : DbContext
{
    public AnalyticsDbContext(DbContextOptions<AnalyticsDbContext> options) : base(options) { }

    public DbSet<OutboxMessage> Messages => Set<OutboxMessage>();
    public DbSet<AnalyticsCursor> Cursors => Set<AnalyticsCursor>();
    public DbSet<EventRollup> EventRollups => Set<EventRollup>();
    public DbSet<PaymentFunnelRollup> PaymentFunnelRollups => Set<PaymentFunnelRollup>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.AddOutbox(ownsMigration: false);
        builder.AddAnalytics();
    }
}
