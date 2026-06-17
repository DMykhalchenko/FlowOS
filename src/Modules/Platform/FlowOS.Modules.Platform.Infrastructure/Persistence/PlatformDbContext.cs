using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Places;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Tenants;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace FlowOS.Modules.Platform.Infrastructure.Persistence;

public sealed class PlatformDbContext : IdentityDbContext<FlowOSUser, FlowOSRole, Guid>
{
    public PlatformDbContext(DbContextOptions<PlatformDbContext> options) : base(options) { }

    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<AdminAuditLog> AdminAuditLogs => Set<AdminAuditLog>();
    public DbSet<PlaceCharacteristics> PlaceCharacteristics => Set<PlaceCharacteristics>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.UseOpenIddict();

        builder.Entity<FlowOSUser>(b =>
        {
            b.Property(u => u.TenantId)
             .HasConversion(
                 id => id == null ? (Guid?)null : id.Value.Value,
                 raw => raw == null ? (TenantId?)null : new TenantId(raw.Value))
             .HasColumnName("tenant_id");
        });

        builder.Entity<Tenant>(b =>
        {
            b.ToTable("tenants", "platform");
            b.HasKey(t => t.Id);
            b.Property(t => t.Id)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("id");
            b.Property(t => t.Name).HasColumnName("name").HasMaxLength(200);
            b.Property(t => t.Slug).HasColumnName("slug").HasMaxLength(100);
            b.Property(t => t.Status).HasColumnName("status");
            b.Property(t => t.TimeZoneId).HasColumnName("time_zone_id").HasMaxLength(64)
             .HasDefaultValue(Tenant.DefaultTimeZoneId);
            b.Property(t => t.StreetAddress).HasColumnName("street_address").HasMaxLength(500);
            b.Property(t => t.AddressLocality).HasColumnName("address_locality").HasMaxLength(200);
            b.Property(t => t.Telephone).HasColumnName("telephone").HasMaxLength(50);
            b.Property(t => t.GoogleBusinessProfileUrl).HasColumnName("google_business_profile_url").HasMaxLength(2048);
            b.Ignore(t => t.DomainEvents);
            b.HasIndex(t => t.Slug).IsUnique().HasDatabaseName("ix_tenants_slug");
        });

        builder.Entity<AdminAuditLog>(b =>
        {
            b.ToTable("admin_audit_logs", "platform");
            b.HasKey(a => a.Id);
            b.Property(a => a.Id).HasColumnName("id");
            b.Property(a => a.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(a => a.Actor).HasColumnName("actor").HasMaxLength(256);
            b.Property(a => a.Action).HasColumnName("action").HasMaxLength(50);
            b.Property(a => a.Reason).HasColumnName("reason").HasMaxLength(500);
            b.Property(a => a.OccurredAt).HasColumnName("occurred_at");
            b.HasIndex(nameof(AdminAuditLog.TenantId)).HasDatabaseName("ix_admin_audit_logs_tenant_id");
        });

        builder.Entity<PlaceCharacteristics>(b =>
        {
            b.ToTable("place_characteristics", "platform");
            b.HasKey(p => p.TenantId);
            b.Property(p => p.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            var disciplinesWelcomedProp = b.Property(p => p.DisciplinesWelcomed)
             .HasColumnName("disciplines_welcomed")
             .HasColumnType("jsonb")
             .HasConversion(
                 v => System.Text.Json.JsonSerializer.Serialize(v, (System.Text.Json.JsonSerializerOptions?)null),
                 v => (IReadOnlyList<string>)(System.Text.Json.JsonSerializer.Deserialize<List<string>>(v, (System.Text.Json.JsonSerializerOptions?)null) ?? new List<string>()));
            // Value comparer so EF tracks element-level edits (a converted collection without one is
            // compared by reference → updates can be missed). Mirrors PractitionerProfile.Disciplines.
            disciplinesWelcomedProp.Metadata.SetValueComparer(new ValueComparer<IReadOnlyList<string>>(
                (a, c) => a != null && c != null && a.SequenceEqual(c),
                v => v.Aggregate(0, (h, s) => HashCode.Combine(h, s.GetHashCode())),
                v => (IReadOnlyList<string>)v.ToList()));
            b.Ignore(p => p.DomainEvents);
        });
    }
}
