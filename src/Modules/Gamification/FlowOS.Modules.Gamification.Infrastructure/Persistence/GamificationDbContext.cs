using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Gamification.Infrastructure.Persistence;

public sealed class GamificationDbContext : DbContext
{
    public GamificationDbContext(DbContextOptions<GamificationDbContext> options) : base(options) { }

    public DbSet<Achievement> Achievements => Set<Achievement>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<Achievement>(b =>
        {
            b.ToTable("achievements", "gamification");
            b.HasKey(a => a.Id);
            b.Property(a => a.Id)
             .HasConversion(id => id.Value, raw => new AchievementId(raw))
             .HasColumnName("id");
            b.Property(a => a.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(a => a.ClientId)
             .HasConversion(id => id.Value, raw => new AchievementClientId(raw))
             .HasColumnName("client_id");
            b.Property(a => a.Type).HasColumnName("type");
            b.Property(a => a.IsUnlocked).HasColumnName("is_unlocked");
            b.Property(a => a.UnlockedAt).HasColumnName("unlocked_at");
            b.Property(a => a.TriggerRef).HasColumnName("trigger_ref").HasMaxLength(256);
            b.Ignore(a => a.DomainEvents);

            b.HasIndex(nameof(Achievement.TenantId), nameof(Achievement.ClientId))
             .HasDatabaseName("ix_achievements_tenant_client");
            b.HasIndex(nameof(Achievement.TenantId), nameof(Achievement.ClientId), nameof(Achievement.Type))
             .IsUnique()
             .HasDatabaseName("uq_achievements_tenant_client_type");
        });
    }
}
