// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore;

namespace FlowOS.BuildingBlocks.Infrastructure.Outbox;

// The drain's own view of the log. Every module context maps the same table (it must — the events are
// written in the aggregate's transaction), but the WORKER belongs to no module, so it reads through a
// context of its own rather than borrowing one module's.
//
// It owns no migration: PlatformDbContext creates the table (see AddOutbox).
public sealed class OutboxDbContext : DbContext
{
    public OutboxDbContext(DbContextOptions<OutboxDbContext> options) : base(options) { }

    public DbSet<OutboxMessage> Messages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.AddOutbox();
    }
}
