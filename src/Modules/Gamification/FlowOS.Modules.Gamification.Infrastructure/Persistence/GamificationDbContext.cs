// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;

namespace FlowOS.Modules.Gamification.Infrastructure.Persistence;

public sealed class GamificationDbContext : DbContext
{
    // DEC-154 item 2 — the database holds the rule the factories already hold: a tenant is present iff the
    // subject is a client (a platform actor has no tenant, DEC-011).
    private const string TenantMatchesSubject =
        "(subject_kind = 'Client' AND tenant_id IS NOT NULL) OR (subject_kind = 'PlatformActor' AND tenant_id IS NULL)";

    public GamificationDbContext(DbContextOptions<GamificationDbContext> options) : base(options) { }

    public DbSet<Achievement> Achievements => Set<Achievement>();
    public DbSet<PointTransaction> PointTransactions => Set<PointTransaction>();
    public DbSet<Reward> Rewards => Set<Reward>();
    public DbSet<RewardGrant> RewardGrants => Set<RewardGrant>();
    public DbSet<RewardRule> RewardRules => Set<RewardRule>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.AddOutbox(ownsMigration: false);

        builder.Entity<Achievement>(b =>
        {
            b.ToTable("achievements", "gamification", t => t.HasCheckConstraint(
                "ck_achievements_tenant_matches_subject", TenantMatchesSubject));
            b.HasKey(a => a.Id);
            b.Property(a => a.Id)
             .HasConversion(id => id.Value, raw => new AchievementId(raw))
             .HasColumnName("id");
            b.Property(a => a.TenantId)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new TenantId(raw.Value) : (TenantId?)null)
             .HasColumnName("tenant_id");
            b.Property(a => a.SubjectKind).HasColumnName("subject_kind").HasConversion<string>().HasMaxLength(32);
            b.Property(a => a.SubjectId).HasColumnName("subject_id");
            b.Ignore(a => a.Subject);
            b.Property(a => a.Type).HasColumnName("type");
            b.Property(a => a.IsUnlocked).HasColumnName("is_unlocked");
            b.Property(a => a.UnlockedAt).HasColumnName("unlocked_at");
            b.Property(a => a.TriggerRef).HasColumnName("trigger_ref").HasMaxLength(256);
            b.Ignore(a => a.DomainEvents);

            b.HasIndex(nameof(Achievement.TenantId), nameof(Achievement.SubjectKind), nameof(Achievement.SubjectId))
             .HasDatabaseName("ix_achievements_tenant_subject");
            // DEC-154 item 3 — keyed on the subject, and NULLS NOT DISTINCT: every teacher-plan row has
            // tenant_id NULL, and a unique index otherwise never lets two NULLs collide.
            b.HasIndex(nameof(Achievement.TenantId), nameof(Achievement.SubjectKind), nameof(Achievement.SubjectId), nameof(Achievement.Type))
             .IsUnique()
             .AreNullsDistinct(false)
             .HasDatabaseName("uq_achievements_tenant_subject_type");
        });

        builder.Entity<PointTransaction>(b =>
        {
            b.ToTable("point_transactions", "gamification", t => t.HasCheckConstraint(
                "ck_point_transactions_tenant_matches_subject", TenantMatchesSubject));
            b.HasKey(t => t.Id);
            b.Property(t => t.Id)
             .HasConversion(id => id.Value, raw => new PointTransactionId(raw))
             .HasColumnName("id");
            b.Property(t => t.TenantId)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new TenantId(raw.Value) : (TenantId?)null)
             .HasColumnName("tenant_id");
            b.Property(t => t.SubjectKind).HasColumnName("subject_kind").HasConversion<string>().HasMaxLength(32);
            b.Property(t => t.SubjectId).HasColumnName("subject_id");
            b.Ignore(t => t.Subject);
            b.Property(t => t.Delta).HasColumnName("delta");
            b.Property(t => t.Source).HasColumnName("source").HasMaxLength(256);
            b.Property(t => t.Reason).HasColumnName("reason").HasMaxLength(512);
            b.Property(t => t.OccurredAt).HasColumnName("occurred_at");
            b.Ignore(t => t.DomainEvents);

            b.HasIndex(nameof(PointTransaction.TenantId), nameof(PointTransaction.SubjectKind), nameof(PointTransaction.SubjectId))
             .HasDatabaseName("ix_point_transactions_tenant_subject");
            b.HasIndex(nameof(PointTransaction.TenantId), nameof(PointTransaction.SubjectKind), nameof(PointTransaction.SubjectId), nameof(PointTransaction.Source))
             .IsUnique()
             .AreNullsDistinct(false)
             .HasDatabaseName("uq_point_transactions_tenant_subject_source");
        });

        builder.Entity<Reward>(b =>
        {
            // DEC-248 item 4 — the PlanOwner rule: a tenant is present iff the owner is a studio, and then equals it.
            b.ToTable("rewards", "gamification", t => t.HasCheckConstraint(
                "ck_rewards_tenant_matches_owner",
                "(owner_kind = 'Studio' AND tenant_id IS NOT NULL AND tenant_id = owner_id) OR (owner_kind = 'Practitioner' AND tenant_id IS NULL)"));
            b.HasKey(r => r.Id);
            b.Property(r => r.Id)
             .HasConversion(id => id.Value, raw => new RewardId(raw))
             .HasColumnName("id");
            b.Property(r => r.TenantId)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new TenantId(raw.Value) : (TenantId?)null)
             .HasColumnName("tenant_id");
            b.Property(r => r.OwnerKind).HasColumnName("owner_kind").HasConversion<string>().HasMaxLength(32);
            b.Property(r => r.OwnerId).HasColumnName("owner_id");
            b.Ignore(r => r.Owner);
            b.Property(r => r.Name).HasColumnName("name").HasMaxLength(200);
            b.Property(r => r.PointCost).HasColumnName("point_cost");
            b.Property(r => r.IsActive).HasColumnName("is_active");

            b.HasIndex(nameof(Reward.TenantId), nameof(Reward.IsActive))
             .HasDatabaseName("ix_rewards_tenant_active");
            // A teacher's rewards have tenant_id NULL, so they are found by owner, not by tenant.
            b.HasIndex(nameof(Reward.OwnerKind), nameof(Reward.OwnerId), nameof(Reward.IsActive))
             .HasDatabaseName("ix_rewards_owner_active");
        });

        builder.Entity<RewardRule>(b =>
        {
            // The same owner rule as rewards: a tenant is present iff the owner is a studio, and then equals it.
            b.ToTable("reward_rules", "gamification", t => t.HasCheckConstraint(
                "ck_reward_rules_tenant_matches_owner",
                "(owner_kind = 'Studio' AND tenant_id IS NOT NULL AND tenant_id = owner_id) OR (owner_kind = 'Practitioner' AND tenant_id IS NULL)"));
            b.HasKey(r => r.Id);
            b.Property(r => r.Id)
             .HasConversion(id => id.Value, raw => new RewardRuleId(raw))
             .HasColumnName("id");
            b.Property(r => r.TenantId)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new TenantId(raw.Value) : (TenantId?)null)
             .HasColumnName("tenant_id");
            b.Property(r => r.OwnerKind).HasColumnName("owner_kind").HasConversion<string>().HasMaxLength(32);
            b.Property(r => r.OwnerId).HasColumnName("owner_id");
            b.Ignore(r => r.Owner);
            // Strings, not ordinals (AGENTS.md → Code Conventions): both sets grow, and a value inserted in the middle of an
            // ordinal-persisted enum silently relabels rows already stored.
            b.Property(r => r.Trigger).HasColumnName("trigger").HasConversion<string>().HasMaxLength(32);
            b.Property(r => r.Threshold).HasColumnName("threshold");
            b.Property(r => r.Kind).HasColumnName("kind").HasConversion<string>().HasMaxLength(32);
            b.Property(r => r.Value).HasColumnName("value");
            b.Property(r => r.BadgeName).HasColumnName("badge_name").HasMaxLength(BadgeSpec.MaxName);
            b.Property(r => r.BadgeIconKey).HasColumnName("badge_icon_key").HasMaxLength(BadgeSpec.MaxIconKey);
            b.Property(r => r.BadgeDescription).HasColumnName("badge_description").HasMaxLength(BadgeSpec.MaxDescription);
            b.Ignore(r => r.Badge);
            b.Property(r => r.IsActive).HasColumnName("is_active");
            b.Property(r => r.CreatedAt).HasColumnName("created_at");
            b.Property(r => r.UpdatedAt).HasColumnName("updated_at");
            b.Ignore(r => r.DomainEvents);

            // A teacher's rules have tenant_id NULL, so they are found by owner, not by tenant. No DB rule says «a teacher gets badges
            // only»: that restriction is temporary (RewardRule.AllowedKinds) and lifting it should not need a migration.
            b.HasIndex(nameof(RewardRule.OwnerKind), nameof(RewardRule.OwnerId), nameof(RewardRule.Trigger), nameof(RewardRule.IsActive))
             .HasDatabaseName("ix_reward_rules_owner_trigger_active");
        });

        builder.Entity<RewardGrant>(b =>
        {
            // A grant is the redemption of a priced reward OR the outcome of a rule, never both and never neither (#7397).
            b.ToTable("reward_grants", "gamification", t =>
            {
                t.HasCheckConstraint("ck_reward_grants_tenant_matches_subject", TenantMatchesSubject);
                t.HasCheckConstraint("ck_reward_grants_reward_xor_rule", "(reward_id IS NOT NULL) <> (rule_id IS NOT NULL)");
            });
            b.HasKey(g => g.Id);
            b.Property(g => g.Id)
             .HasConversion(id => id.Value, raw => new RewardGrantId(raw))
             .HasColumnName("id");
            b.Property(g => g.TenantId)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new TenantId(raw.Value) : (TenantId?)null)
             .HasColumnName("tenant_id");
            b.Property(g => g.SubjectKind).HasColumnName("subject_kind").HasConversion<string>().HasMaxLength(32);
            b.Property(g => g.SubjectId).HasColumnName("subject_id");
            b.Ignore(g => g.Subject);
            b.Property(g => g.RewardId)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new RewardId(raw.Value) : (RewardId?)null)
             .HasColumnName("reward_id");
            b.Property(g => g.RuleId)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new RewardRuleId(raw.Value) : (RewardRuleId?)null)
             .HasColumnName("rule_id");
            b.Property(g => g.RuleKind).HasColumnName("rule_kind").HasConversion<string>().HasMaxLength(32);
            b.Property(g => g.BadgeName).HasColumnName("badge_name").HasMaxLength(BadgeSpec.MaxName);
            b.Property(g => g.BadgeIconKey).HasColumnName("badge_icon_key").HasMaxLength(BadgeSpec.MaxIconKey);
            b.Property(g => g.BadgeDescription).HasColumnName("badge_description").HasMaxLength(BadgeSpec.MaxDescription);
            b.Property(g => g.RevokedAt).HasColumnName("revoked_at");
            b.Ignore(g => g.IsRevoked);
            b.Property(g => g.PointsSpent).HasColumnName("points_spent");
            b.Property(g => g.Source).HasColumnName("source").HasMaxLength(256);
            b.Property(g => g.GrantedAt).HasColumnName("granted_at");
            b.Ignore(g => g.DomainEvents);

            b.HasIndex(nameof(RewardGrant.TenantId), nameof(RewardGrant.SubjectKind), nameof(RewardGrant.SubjectId))
             .HasDatabaseName("ix_reward_grants_tenant_subject");
            b.HasIndex(nameof(RewardGrant.TenantId), nameof(RewardGrant.SubjectKind), nameof(RewardGrant.SubjectId), nameof(RewardGrant.Source))
             .IsUnique()
             .AreNullsDistinct(false)
             .HasDatabaseName("uq_reward_grants_tenant_subject_source");
        });
    }
}
