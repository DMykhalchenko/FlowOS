using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;

namespace FlowOS.Modules.Memberships.Infrastructure.Persistence;

public sealed class MembershipsDbContext : DbContext
{
    public MembershipsDbContext(DbContextOptions<MembershipsDbContext> options) : base(options) { }

    public DbSet<Membership> Memberships => Set<Membership>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.AddOutbox(ownsMigration: false);

        builder.Entity<Membership>(b =>
        {
            b.ToTable("memberships", "memberships");
            b.HasKey(m => m.Id);
            b.Property(m => m.Id)
             .HasConversion(id => id.Value, raw => new MembershipId(raw))
             .HasColumnName("id");
            b.Property(m => m.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(m => m.ClientId)
             .HasConversion(id => id.Value, raw => new MembershipClientId(raw))
             .HasColumnName("client_id");
            b.Property(m => m.PlanName).HasColumnName("plan_name").HasMaxLength(128);
            b.Property(m => m.RemainingVisits).HasColumnName("remaining_visits");
            b.Property(m => m.IsUnlimited).HasColumnName("is_unlimited").HasDefaultValue(false);
            b.Property(m => m.Status).HasColumnName("status");
            b.Property(m => m.ValidFrom).HasColumnName("valid_from");
            b.Property(m => m.ValidUntil).HasColumnName("valid_until");
            b.Ignore(m => m.DomainEvents);

            b.HasIndex(nameof(Membership.TenantId)).HasDatabaseName("ix_memberships_tenant_id");
            b.HasIndex(nameof(Membership.TenantId), nameof(Membership.ClientId))
             .HasDatabaseName("ix_memberships_tenant_client");
        });
    }
}
