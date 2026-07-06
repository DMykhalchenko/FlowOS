using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Configurations;

internal sealed class StudentStudioEdgeConfiguration : IEntityTypeConfiguration<StudentStudioEdge>
{
    public void Configure(EntityTypeBuilder<StudentStudioEdge> b)
    {
        b.ToTable("student_studio_edges", "relationships");
        b.HasKey(e => e.Id);

        b.Property(e => e.Id)
         .HasConversion(id => id.Value, raw => StudentStudioEdgeId.From(raw))
         .HasColumnName("id");

        b.Property(e => e.StudentId)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .HasColumnName("student_actor_id");

        // StudioId is a reference to the studio's tenant, NOT a tenancy-ownership marker (the edge is
        // IPlatformOwned, not ITenantOwned) — stored as a plain Guid column.
        b.Property(e => e.StudioId)
         .HasConversion(id => id.Value, raw => new TenantId(raw))
         .HasColumnName("studio_tenant_id");

        b.Property(e => e.EstablishedAt).HasColumnName("established_at");

        b.HasIndex(nameof(StudentStudioEdge.StudentId), nameof(StudentStudioEdge.StudioId))
         .IsUnique()
         .HasDatabaseName("uq_student_studio_edges_pair");

        b.HasIndex(nameof(StudentStudioEdge.StudioId))
         .HasDatabaseName("ix_student_studio_edges_studio");

        b.Ignore(e => e.ActorId);
        b.Ignore(e => e.DomainEvents);
    }
}
