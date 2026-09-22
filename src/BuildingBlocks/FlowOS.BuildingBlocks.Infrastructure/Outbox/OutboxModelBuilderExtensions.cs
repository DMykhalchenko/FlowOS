// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Privacy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FlowOS.BuildingBlocks.Infrastructure.Outbox;

public static class OutboxModelBuilderExtensions
{
    public const string Schema = "flowos";
    public const string Table = "outbox_messages";

    // ONE outbox table, mapped into every module's DbContext.
    //
    // It has to be one table, because the ordering guarantee is global: a drain that reads "what
    // happened, in order" cannot reconstruct that order from 16 independent tables with 16
    // independent sequences. And it CAN be one table without breaking the module boundary, because
    // all contexts share one PostgreSQL database (ADR-0002) — so the aggregate's transaction and the
    // event's INSERT are literally the same transaction, which is the entire point.
    //
    // Exactly one context owns the migration (`ownsMigration: true`); the rest map the same table
    // read/write but generate no DDL for it, or 16 migrations would each try to create it.
    // The personal-data projection travels WITH the outbox rather than being a second call every
    // context has to remember (#4618). Both tables are written by the same interceptor, in the same
    // transaction, for the same reason; and a module that mapped one and forgot the other would lose
    // that module's personal data from every export, silently and with nothing failing. Coupling them
    // means a new DbContext cannot opt out of the projection by omission.
    public static ModelBuilder AddOutbox(this ModelBuilder builder, bool ownsMigration = false)
    {
        builder.AddPersonalDataProjection(ownsMigration);

        builder.Entity<OutboxMessage>(b =>
        {
            b.ToTable(Table, Schema, t =>
            {
                if (!ownsMigration)
                {
                    t.ExcludeFromMigrations();
                }
            });

            // The KEY is the commit order, not the Guid. An outbox row's identity IS its position in
            // the stream: the drain reads "what happened, in order", so the order is the one thing
            // the row cannot be without. (It is also the only shape in which both PostgreSQL and
            // SQLite generate the value — SQLite auto-assigns an integer only for its primary key —
            // which keeps the atomicity test runnable in the ordinary CI gate rather than behind a
            // container.)
            b.HasKey(m => m.Sequence);
            b.Property(m => m.Sequence)
             .HasColumnName("sequence")
             .ValueGeneratedOnAdd();

            // Still a stable public identifier for the row — what an idempotent handler records as
            // "I have already seen this one".
            b.Property(m => m.Id).HasColumnName("id");
            b.HasIndex(m => m.Id).IsUnique();

            b.Property(m => m.TenantId)
             .HasConversion(new TenantIdNullableConverter())
             .HasColumnName("tenant_id")
             .IsRequired(false);

            b.Property(m => m.EventType).HasColumnName("event_type").HasMaxLength(512).IsRequired();
            b.Property(m => m.Payload).HasColumnName("payload").IsRequired();
            b.Property(m => m.OccurredAtUtc).HasColumnName("occurred_at_utc");
            b.Property(m => m.HandledAtUtc).HasColumnName("handled_at_utc");
            b.Property(m => m.Attempts).HasColumnName("attempts").HasDefaultValue(0);
            b.Property(m => m.LastError).HasColumnName("last_error");
            b.Property(m => m.WasRequeued).HasColumnName("was_requeued").HasDefaultValue(false);

            // The drain's only query: unhandled, in commit order.
            b.HasIndex(m => new { m.HandledAtUtc, m.Sequence });
        });

        return builder;
    }

    private sealed class TenantIdNullableConverter
        : Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<TenantId?, Guid?>
    {
        public TenantIdNullableConverter()
            : base(
                id => id.HasValue ? id.Value.Value : default(Guid?),
                raw => raw.HasValue ? new TenantId(raw.Value) : default(TenantId?))
        {
        }
    }
}
