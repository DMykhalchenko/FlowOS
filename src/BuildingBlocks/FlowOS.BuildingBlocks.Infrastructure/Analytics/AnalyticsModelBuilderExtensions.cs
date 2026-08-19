// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace FlowOS.BuildingBlocks.Infrastructure.Analytics;

public static class AnalyticsModelBuilderExtensions
{
    public const string Schema = "analytics";

    public static ModelBuilder AddAnalytics(this ModelBuilder builder)
    {
        builder.Entity<AnalyticsCursor>(b =>
        {
            b.ToTable("cursor", Schema);
            b.HasKey(c => c.Id);
            b.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
            b.Property(c => c.LastProcessedSequence).HasColumnName("last_processed_sequence");
            b.Property(c => c.UpdatedAtUtc).HasColumnName("updated_at_utc");
        });

        builder.Entity<EventRollup>(b =>
        {
            b.ToTable("event_rollup", Schema);
            b.HasKey(r => r.Id);
            b.Property(r => r.Id).HasColumnName("id");
            b.Property(r => r.TenantId)
             .HasConversion(new TenantIdNullableConverter())
             .HasColumnName("tenant_id")
             .IsRequired(false);
            b.Property(r => r.EventType).HasColumnName("event_type").HasMaxLength(512).IsRequired();
            b.Property(r => r.BucketStartUtc).HasColumnName("bucket_start_utc");
            b.Property(r => r.Count).HasColumnName("count");

            // The projector's own upsert key: at most one row per (tenant, event type, bucket). A
            // backstop against a second worker instance ever running concurrently, not something the
            // single-instance projector is expected to hit.
            b.HasIndex(r => new { r.TenantId, r.EventType, r.BucketStartUtc })
             .IsUnique()
             .HasDatabaseName("uq_event_rollup_tenant_event_bucket");
        });

        builder.Entity<PaymentFunnelRollup>(b =>
        {
            b.ToTable("payment_funnel_rollup", Schema);
            b.HasKey(r => r.Id);
            b.Property(r => r.Id).HasColumnName("id");
            b.Property(r => r.TenantId)
             .HasConversion(new TenantIdNullableConverter())
             .HasColumnName("tenant_id")
             .IsRequired(false);
            b.Property(r => r.Provider).HasColumnName("provider").HasMaxLength(64).IsRequired();
            b.Property(r => r.Outcome).HasColumnName("outcome").HasMaxLength(64).IsRequired();
            b.Property(r => r.BucketStartUtc).HasColumnName("bucket_start_utc");
            b.Property(r => r.Count).HasColumnName("count");

            b.HasIndex(r => new { r.TenantId, r.Provider, r.Outcome, r.BucketStartUtc })
             .IsUnique()
             .HasDatabaseName("uq_payment_funnel_rollup_tenant_provider_outcome_bucket");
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
}
