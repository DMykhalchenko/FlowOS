using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Integrations.Infrastructure.Persistence;

public sealed class IntegrationsDbContext : DbContext
{
    public IntegrationsDbContext(DbContextOptions<IntegrationsDbContext> options) : base(options) { }

    public DbSet<TenantIntegration> TenantIntegrations => Set<TenantIntegration>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<TenantIntegration>(b =>
        {
            b.ToTable("tenant_integrations", "integrations");
            b.HasKey(e => e.Id);
            b.Property(e => e.Id)
             .HasConversion(id => id.Value, raw => new TenantIntegrationId(raw))
             .HasColumnName("id");
            b.Property(e => e.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(e => e.Provider).HasColumnName("provider");
            b.Property(e => e.Capability).HasColumnName("capability");
            b.Property(e => e.Status).HasColumnName("status");
            b.Property(e => e.IsEnabled).HasColumnName("is_enabled");
            b.Property(e => e.LastSyncAt).HasColumnName("last_sync_at");
            b.Property(e => e.LastError).HasColumnName("last_error");
            b.Property(e => e.CreatedByUserId).HasColumnName("created_by_user_id");
            b.Property(e => e.CreatedAt).HasColumnName("created_at");
            b.Property(e => e.UpdatedAt).HasColumnName("updated_at");

            b.HasIndex(nameof(TenantIntegration.TenantId)).HasDatabaseName("ix_tenant_integrations_tenant_id");
            b.HasIndex(
                nameof(TenantIntegration.TenantId),
                nameof(TenantIntegration.Provider),
                nameof(TenantIntegration.Capability))
             .IsUnique()
             .HasDatabaseName("uq_tenant_integrations_tenant_provider_capability");
        });
    }
}
