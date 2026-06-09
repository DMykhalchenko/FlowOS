using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.LearningPaths.Infrastructure.Persistence;

public sealed class LearningPathsDbContext : DbContext
{
    public LearningPathsDbContext(DbContextOptions<LearningPathsDbContext> options) : base(options) { }

    public DbSet<LearningPath> LearningPaths => Set<LearningPath>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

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
    }
}
