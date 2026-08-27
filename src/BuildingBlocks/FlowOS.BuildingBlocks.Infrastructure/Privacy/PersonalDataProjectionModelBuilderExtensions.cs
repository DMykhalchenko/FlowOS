// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace FlowOS.BuildingBlocks.Infrastructure.Privacy;

public static class PersonalDataProjectionModelBuilderExtensions
{
    public const string Schema = "flowos";
    public const string Table = "personal_data_records";
    public const string ErasureTable = "personal_data_erasures";

    // ONE table, mapped into every module's DbContext — the same arrangement as the outbox beside it,
    // for the same two reasons. It has to be one table, because an export is one person's file and
    // reassembling it from sixteen would put the cross-module join back exactly where #4618 removed
    // it. And it CAN be one table without breaking the module boundary, because all contexts share
    // one PostgreSQL database (ADR-0002), so the aggregate's transaction and this INSERT are literally
    // the same transaction.
    //
    // Exactly one context owns the migration; the rest map it read/write and generate no DDL.
    public static ModelBuilder AddPersonalDataProjection(this ModelBuilder builder, bool ownsMigration = false)
    {
        builder.Entity<PersonalDataRecord>(b =>
        {
            b.ToTable(Table, Schema, t =>
            {
                if (!ownsMigration)
                {
                    t.ExcludeFromMigrations();
                }
            });

            b.HasKey(r => r.Id);
            b.Property(r => r.Id).HasColumnName("id").ValueGeneratedOnAdd();

            b.Property(r => r.ActorId)
             .HasConversion(new PlatformActorIdNullableConverter())
             .HasColumnName("actor_id")
             .IsRequired(false);

            b.Property(r => r.SubjectKind).HasColumnName("subject_kind").HasConversion<string>().HasMaxLength(32);
            b.Property(r => r.SubjectId).HasColumnName("subject_id");

            b.Property(r => r.SubjectTenantId)
             .HasConversion(new TenantIdNullableConverter())
             .HasColumnName("subject_tenant_id")
             .IsRequired(false);

            b.Property(r => r.Section).HasColumnName("section").HasMaxLength(128).IsRequired();
            b.Property(r => r.Fields).HasColumnName("fields").HasColumnType("jsonb").IsRequired();
            b.Property(r => r.Origin).HasColumnName("origin").HasConversion<string>().HasMaxLength(16);
            b.Property(r => r.OccurredAtUtc).HasColumnName("occurred_at_utc");
            b.Property(r => r.ActorResolutionAttemptedAtUtc).HasColumnName("actor_resolution_attempted_at_utc");

            // The export read: one person's file, in the order things happened.
            b.HasIndex(nameof(PersonalDataRecord.ActorId), nameof(PersonalDataRecord.OccurredAtUtc))
             .HasDatabaseName("ix_personal_data_records_actor_occurred");

            // The resolution pass's only query: rows still waiting to be attached to an account,
            // grouped by the client they name. Filtered, so it stays small however large the table
            // grows — in the steady state almost every row is already resolved.
            // The resolution pass's only query: rows still waiting for an account, least-recently-tried
            // first. The attempt stamp leads the index because that is what the pass orders by — a row
            // that can never resolve must not hold the front of the queue against rows written after it.
            b.HasIndex(
                 nameof(PersonalDataRecord.ActorResolutionAttemptedAtUtc),
                 nameof(PersonalDataRecord.SubjectTenantId),
                 nameof(PersonalDataRecord.SubjectId))
             .HasFilter("actor_id IS NULL")
             .HasDatabaseName("ix_personal_data_records_unresolved");
        });

        builder.Entity<PersonalDataErasure>(b =>
        {
            b.ToTable(ErasureTable, Schema, t =>
            {
                if (!ownsMigration)
                {
                    t.ExcludeFromMigrations();
                }
            });

            b.HasKey(e => e.Id);
            b.Property(e => e.Id).HasColumnName("id").ValueGeneratedOnAdd();
            b.Property(e => e.SubjectKind).HasColumnName("subject_kind").HasConversion<string>().HasMaxLength(32);
            b.Property(e => e.SubjectId).HasColumnName("subject_id");
            b.Property(e => e.SubjectTenantId)
             .HasConversion(new TenantIdNullableConverter())
             .HasColumnName("subject_tenant_id")
             .IsRequired(false);
            b.Property(e => e.RequestedAtUtc).HasColumnName("requested_at_utc");
            b.Property(e => e.CompletedAtUtc).HasColumnName("completed_at_utc");
            b.Property(e => e.RemovedRecords).HasColumnName("removed_records");

            // The sweep's only query: instructions not yet carried out, oldest first. Filtered, so it
            // stays small forever — completed rows are kept as the audit trail and never scanned again.
            b.HasIndex(nameof(PersonalDataErasure.RequestedAtUtc))
             .HasFilter("completed_at_utc IS NULL")
             .HasDatabaseName("ix_personal_data_erasures_pending");
        });

        return builder;
    }

    private sealed class TenantIdNullableConverter : ValueConverter<TenantId?, Guid?>
    {
        public TenantIdNullableConverter()
            : base(
                id => id.HasValue ? id.Value.Value : default(Guid?),
                raw => raw.HasValue ? new TenantId(raw.Value) : default(TenantId?))
        {
        }
    }

    private sealed class PlatformActorIdNullableConverter : ValueConverter<PlatformActorId?, Guid?>
    {
        public PlatformActorIdNullableConverter()
            : base(
                id => id.HasValue ? id.Value.Value : default(Guid?),
                raw => raw.HasValue ? new PlatformActorId(raw.Value) : default(PlatformActorId?))
        {
        }
    }
}
