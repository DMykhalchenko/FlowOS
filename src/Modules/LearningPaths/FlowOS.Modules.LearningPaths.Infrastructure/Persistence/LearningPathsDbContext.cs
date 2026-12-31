// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;

namespace FlowOS.Modules.LearningPaths.Infrastructure.Persistence;

public sealed class LearningPathsDbContext : DbContext
{
    public LearningPathsDbContext(DbContextOptions<LearningPathsDbContext> options) : base(options) { }

    public DbSet<LearningPath> LearningPaths => Set<LearningPath>();
    public DbSet<Enrollment> Enrollments => Set<Enrollment>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.AddOutbox(ownsMigration: false);

        builder.Entity<LearningPath>(b =>
        {
            // DEC-146 (item 5 is DEC-154's) — the database holds the rule Create already holds: a tenant is present iff the owner is
            // a studio, and then equals the owner's id.
            b.ToTable("learning_paths", "learning_paths", t => t.HasCheckConstraint(
                "ck_learning_paths_tenant_matches_owner",
                "(owner_kind = 'Studio' AND tenant_id IS NOT NULL AND tenant_id = owner_id) OR (owner_kind = 'Practitioner' AND tenant_id IS NULL)"));
            b.HasKey(p => p.Id);
            b.Property(p => p.Id)
             .HasConversion(id => id.Value, raw => new LearningPathId(raw))
             .HasColumnName("id");
            b.Property(p => p.TenantId)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new TenantId(raw.Value) : (TenantId?)null)
             .HasColumnName("tenant_id");
            b.Property(p => p.OwnerKind).HasColumnName("owner_kind").HasConversion<string>().HasMaxLength(32);
            b.Property(p => p.OwnerId).HasColumnName("owner_id");
            b.Ignore(p => p.Owner);
            b.Property(p => p.Slug).HasColumnName("slug").HasMaxLength(200);
            b.Property(p => p.Title).HasColumnName("title").HasMaxLength(300);
            b.Property(p => p.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(32);
            b.Property(p => p.CreatedAt).HasColumnName("created_at");
            b.Property(p => p.UpdatedAt).HasColumnName("updated_at");
            b.Property(p => p.PublishedAt).HasColumnName("published_at");
            // D20-L1 (DEC-246) — stored by name, so the enum's order is not a storage order. A plan from before the form existed reads as Steps.
            b.Property(p => p.Form).HasColumnName("form").HasConversion<string>().HasMaxLength(32).HasDefaultValue(PathForm.Steps);
            b.PrimitiveCollection<List<string>>("_levels").HasColumnName("levels").HasDefaultValueSql("ARRAY[]::text[]");
            b.Ignore(p => p.Levels);
            b.Property(p => p.HoursGoalMinutes).HasColumnName("hours_goal_minutes");
            b.Property(p => p.AudienceKind).HasColumnName("audience_kind").HasConversion<string>().HasMaxLength(32);
            b.Property(p => p.AudienceId).HasColumnName("audience_id");
            b.Ignore(p => p.Audience);
            b.Ignore(p => p.IsPersonal);
            b.Property(p => p.DisciplineKey).HasColumnName("discipline_key").HasMaxLength(PathStep.MaxDisciplineKeyLength);
            b.Property(p => p.SecondDisciplineKey).HasColumnName("second_discipline_key").HasMaxLength(PathStep.MaxDisciplineKeyLength);
            b.Property(p => p.FirstEnrolledAt).HasColumnName("first_enrolled_at");
            b.Ignore(p => p.IsFormLocked);
            // ADR-0029 — «the form is fixed from the first enrolment» is a rule about two writers (a form change, a first enrolment), so the plan
            // row carries the version that makes the second of them reload and answer against the first.
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
            b.Ignore(p => p.DomainEvents);

            b.OwnsMany(p => p.Steps, s =>
            {
                s.ToTable("learning_path_steps", "learning_paths");
                s.WithOwner().HasForeignKey("learning_path_id");
                s.HasKey(x => x.Id);
                s.Property(x => x.Id)
                 .HasConversion(id => id.Value, raw => new StepId(raw))
                 .HasColumnName("id");
                s.Property(x => x.Order).HasColumnName("order");
                s.Property(x => x.Title).HasColumnName("title").HasMaxLength(300);
                s.Property(x => x.ContentPageId).HasColumnName("content_page_id");
                s.Property(x => x.IsRequired).HasColumnName("is_required");
                s.Property(x => x.DisciplineKey).HasColumnName("discipline_key").HasMaxLength(PathStep.MaxDisciplineKeyLength);
                s.Property(x => x.SeriesId).HasColumnName("series_id");
                s.HasIndex("learning_path_id", nameof(PathStep.Order))
                 .HasDatabaseName("ix_learning_path_steps_path_order");
            });

            b.Navigation(p => p.Steps).UsePropertyAccessMode(PropertyAccessMode.Field).HasField("_steps");

            // DEC-146 — a slug is unique per OWNER. Keyed on (kind, id), not on tenant_id: every teacher plan
            // has tenant_id NULL, and Postgres never lets two NULLs collide in a unique index.
            b.HasIndex(p => new { p.OwnerKind, p.OwnerId, p.Slug })
             .IsUnique()
             .HasDatabaseName("uq_learning_paths_owner_slug");
            b.HasIndex(p => new { p.OwnerKind, p.OwnerId, p.Status })
             .HasDatabaseName("ix_learning_paths_owner_status");
        });

        builder.Entity<Enrollment>(b =>
        {
            // DEC-146 — the owner snapshot fixes the tenant and the only subject kind it accepts: a studio plan
            // enrols CRM clients inside its tenant, a teacher plan enrols platform actors with no tenant.
            b.ToTable("enrollments", "learning_paths", t => t.HasCheckConstraint(
                "ck_enrollments_tenant_and_subject_match_owner",
                "(plan_owner_kind = 'Studio' AND tenant_id IS NOT NULL AND tenant_id = plan_owner_id AND subject_kind = 'Client') OR (plan_owner_kind = 'Practitioner' AND tenant_id IS NULL AND subject_kind = 'PlatformActor')"));
            b.HasKey(e => e.Id);
            b.Property(e => e.Id)
             .HasConversion(id => id.Value, raw => new EnrollmentId(raw))
             .HasColumnName("id");
            b.Property(e => e.TenantId)
             .HasConversion(
                 id => id.HasValue ? id.Value.Value : (Guid?)null,
                 raw => raw.HasValue ? new TenantId(raw.Value) : (TenantId?)null)
             .HasColumnName("tenant_id");
            b.Property(e => e.LearningPathId)
             .HasConversion(id => id.Value, raw => new LearningPathId(raw))
             .HasColumnName("learning_path_id");
            b.Property(e => e.PlanOwnerKind).HasColumnName("plan_owner_kind").HasConversion<string>().HasMaxLength(32);
            b.Property(e => e.PlanOwnerId).HasColumnName("plan_owner_id");
            b.Ignore(e => e.PlanOwner);
            // Was client_id. A ClientId and a PlatformActorId share this column, so it is never read
            // without subject_kind beside it.
            b.Property(e => e.SubjectKind).HasColumnName("subject_kind").HasConversion<string>().HasMaxLength(32);
            b.Property(e => e.SubjectId).HasColumnName("subject_id");
            b.Ignore(e => e.Subject);
            b.Ignore(e => e.ClientId);
            b.Property(e => e.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(32);
            b.Property(e => e.EnrolledAt).HasColumnName("enrolled_at");
            b.Property(e => e.CompletedAt).HasColumnName("completed_at");
            b.Property(e => e.Form).HasColumnName("form").HasConversion<string>().HasMaxLength(32).HasDefaultValue(PathForm.Steps);
            b.Property(e => e.LevelCount).HasColumnName("level_count").HasDefaultValue(0);
            b.Property(e => e.HoursGoalMinutes).HasColumnName("hours_goal_minutes");
            b.Property(e => e.LevelIndex).HasColumnName("level_index");
            b.Ignore(e => e.HoursMinutes);
            b.Ignore(e => e.DomainEvents);

            b.OwnsMany(e => e.Progress, p =>
            {
                p.ToTable("enrollment_step_progress", "learning_paths");
                p.WithOwner().HasForeignKey("enrollment_id");
                p.Property(x => x.StepId)
                 .HasConversion(id => id.Value, raw => new StepId(raw))
                 .HasColumnName("step_id");
                p.HasKey("enrollment_id", nameof(StepProgress.StepId));
                p.Property(x => x.IsRequired).HasColumnName("is_required");
                p.Property(x => x.IsComplete).HasColumnName("is_complete");
                p.Property(x => x.CompletedAt).HasColumnName("completed_at");
                p.Property(x => x.CompletedByOccurrenceId).HasColumnName("completed_by_occurrence_id");
            });

            b.Navigation(e => e.Progress).UsePropertyAccessMode(PropertyAccessMode.Field).HasField("_progress");

            // D20-L1 (DEC-246) — one row per attended class: the key is the idempotency of the hours, and the total is a sum, not a counter two
            // writers would overwrite (ADR-0029: a constraint, not a lock).
            b.OwnsMany(e => e.Hours, h =>
            {
                h.ToTable("enrollment_hours", "learning_paths");
                h.WithOwner().HasForeignKey("enrollment_id");
                // Never generated: a row added to an already-loaded enrolment with a key set is otherwise read as an existing one and written as an UPDATE.
                h.Property(x => x.OccurrenceId).HasColumnName("occurrence_id").ValueGeneratedNever();
                h.HasKey("enrollment_id", nameof(HoursEntry.OccurrenceId));
                h.Property(x => x.Minutes).HasColumnName("minutes");
                h.Property(x => x.RecordedAt).HasColumnName("recorded_at");
            });

            b.Navigation(e => e.Hours).UsePropertyAccessMode(PropertyAccessMode.Field).HasField("_hours").AutoInclude();

            b.HasIndex(e => new { e.SubjectKind, e.SubjectId })
             .HasDatabaseName("ix_enrollments_subject");
            b.HasIndex(e => new { e.PlanOwnerKind, e.PlanOwnerId, e.LearningPathId })
             .HasDatabaseName("ix_enrollments_owner_path");
            b.HasIndex(e => new { e.LearningPathId, e.SubjectKind, e.SubjectId, e.Status })
             .HasDatabaseName("ix_enrollments_active_lookup");
        });
    }
}
