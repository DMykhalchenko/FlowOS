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
            b.ToTable("learning_paths", "learning_paths");
            b.HasKey(p => p.Id);
            b.Property(p => p.Id)
             .HasConversion(id => id.Value, raw => new LearningPathId(raw))
             .HasColumnName("id");
            b.Property(p => p.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(p => p.Slug).HasColumnName("slug").HasMaxLength(200);
            b.Property(p => p.Title).HasColumnName("title").HasMaxLength(300);
            b.Property(p => p.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(32);
            b.Property(p => p.CreatedAt).HasColumnName("created_at");
            b.Property(p => p.UpdatedAt).HasColumnName("updated_at");
            b.Property(p => p.PublishedAt).HasColumnName("published_at");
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
                s.Property(x => x.ClassTypeId).HasColumnName("class_type_id");
                s.Property(x => x.IsRequired).HasColumnName("is_required");
                s.HasIndex("learning_path_id", nameof(PathStep.Order))
                 .HasDatabaseName("ix_learning_path_steps_path_order");
            });

            b.Navigation(p => p.Steps).UsePropertyAccessMode(PropertyAccessMode.Field).HasField("_steps");

            b.HasIndex(nameof(LearningPath.TenantId), nameof(LearningPath.Slug))
             .IsUnique()
             .HasDatabaseName("uq_learning_paths_tenant_slug");
            b.HasIndex(nameof(LearningPath.TenantId), nameof(LearningPath.Status))
             .HasDatabaseName("ix_learning_paths_tenant_status");
        });

        builder.Entity<Enrollment>(b =>
        {
            b.ToTable("enrollments", "learning_paths");
            b.HasKey(e => e.Id);
            b.Property(e => e.Id)
             .HasConversion(id => id.Value, raw => new EnrollmentId(raw))
             .HasColumnName("id");
            b.Property(e => e.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(e => e.LearningPathId)
             .HasConversion(id => id.Value, raw => new LearningPathId(raw))
             .HasColumnName("learning_path_id");
            b.Property(e => e.ClientId).HasColumnName("client_id");
            b.Property(e => e.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(32);
            b.Property(e => e.EnrolledAt).HasColumnName("enrolled_at");
            b.Property(e => e.CompletedAt).HasColumnName("completed_at");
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
            });

            b.Navigation(e => e.Progress).UsePropertyAccessMode(PropertyAccessMode.Field).HasField("_progress");

            b.HasIndex(nameof(Enrollment.TenantId), nameof(Enrollment.ClientId))
             .HasDatabaseName("ix_enrollments_tenant_client");
            b.HasIndex(nameof(Enrollment.TenantId), nameof(Enrollment.LearningPathId), nameof(Enrollment.ClientId), nameof(Enrollment.Status))
             .HasDatabaseName("ix_enrollments_active_lookup");
        });
    }
}
