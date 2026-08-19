// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;

namespace FlowOS.Modules.Gamification.Infrastructure.Persistence;

public sealed class GamificationDbContext : DbContext
{
    public GamificationDbContext(DbContextOptions<GamificationDbContext> options) : base(options) { }

    public DbSet<Achievement> Achievements => Set<Achievement>();
    public DbSet<PointTransaction> PointTransactions => Set<PointTransaction>();
    public DbSet<Reward> Rewards => Set<Reward>();
    public DbSet<RewardGrant> RewardGrants => Set<RewardGrant>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.AddOutbox(ownsMigration: false);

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

        builder.Entity<PointTransaction>(b =>
        {
            b.ToTable("point_transactions", "gamification");
            b.HasKey(t => t.Id);
            b.Property(t => t.Id)
             .HasConversion(id => id.Value, raw => new PointTransactionId(raw))
             .HasColumnName("id");
            b.Property(t => t.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(t => t.ClientId)
             .HasConversion(id => id.Value, raw => new AchievementClientId(raw))
             .HasColumnName("client_id");
            b.Property(t => t.Delta).HasColumnName("delta");
            b.Property(t => t.Source).HasColumnName("source").HasMaxLength(256);
            b.Property(t => t.Reason).HasColumnName("reason").HasMaxLength(512);
            b.Property(t => t.OccurredAt).HasColumnName("occurred_at");
            b.Ignore(t => t.DomainEvents);

            b.HasIndex(nameof(PointTransaction.TenantId), nameof(PointTransaction.ClientId))
             .HasDatabaseName("ix_point_transactions_tenant_client");
            b.HasIndex(nameof(PointTransaction.TenantId), nameof(PointTransaction.Source))
             .IsUnique()
             .HasDatabaseName("uq_point_transactions_tenant_source");
        });

        builder.Entity<Reward>(b =>
        {
            b.ToTable("rewards", "gamification");
            b.HasKey(r => r.Id);
            b.Property(r => r.Id)
             .HasConversion(id => id.Value, raw => new RewardId(raw))
             .HasColumnName("id");
            b.Property(r => r.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(r => r.Name).HasColumnName("name").HasMaxLength(200);
            b.Property(r => r.PointCost).HasColumnName("point_cost");
            b.Property(r => r.IsActive).HasColumnName("is_active");

            b.HasIndex(nameof(Reward.TenantId), nameof(Reward.IsActive))
             .HasDatabaseName("ix_rewards_tenant_active");
        });

        builder.Entity<RewardGrant>(b =>
        {
            b.ToTable("reward_grants", "gamification");
            b.HasKey(g => g.Id);
            b.Property(g => g.Id)
             .HasConversion(id => id.Value, raw => new RewardGrantId(raw))
             .HasColumnName("id");
            b.Property(g => g.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(g => g.ClientId)
             .HasConversion(id => id.Value, raw => new AchievementClientId(raw))
             .HasColumnName("client_id");
            b.Property(g => g.RewardId)
             .HasConversion(id => id.Value, raw => new RewardId(raw))
             .HasColumnName("reward_id");
            b.Property(g => g.PointsSpent).HasColumnName("points_spent");
            b.Property(g => g.Source).HasColumnName("source").HasMaxLength(256);
            b.Property(g => g.GrantedAt).HasColumnName("granted_at");
            b.Ignore(g => g.DomainEvents);

            b.HasIndex(nameof(RewardGrant.TenantId), nameof(RewardGrant.ClientId))
             .HasDatabaseName("ix_reward_grants_tenant_client");
            b.HasIndex(nameof(RewardGrant.TenantId), nameof(RewardGrant.Source))
             .IsUnique()
             .HasDatabaseName("uq_reward_grants_tenant_source");
        });
    }
}
