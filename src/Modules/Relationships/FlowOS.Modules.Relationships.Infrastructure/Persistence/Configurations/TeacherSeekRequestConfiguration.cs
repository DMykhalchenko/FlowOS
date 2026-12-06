// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Configurations;

internal sealed class TeacherSeekRequestConfiguration : IEntityTypeConfiguration<TeacherSeekRequest>
{
    // Named so EfTeacherSeekRepository can recognise ITS violation and no other: one Open request per (space, discipline).
    internal const string OpenDisciplineUniqueIndex = "ux_teacher_seek_requests_open_discipline";

    public void Configure(EntityTypeBuilder<TeacherSeekRequest> b)
    {
        b.ToTable("teacher_seek_requests", "relationships");
        b.HasKey(e => e.Id);

        b.Property(e => e.Id)
         .HasConversion(id => id.Value, raw => TeacherSeekRequestId.From(raw))
         .HasColumnName("id");

        b.Property(e => e.TenantId)
         .HasConversion(id => id.Value, raw => new TenantId(raw))
         .HasColumnName("tenant_id");

        b.Property(e => e.PublishedBy)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .HasColumnName("published_by_actor_id");

        b.Property(e => e.Discipline).HasMaxLength(TeacherSeekRequest.MaxDisciplineLength).HasColumnName("discipline");

        // The day and part sets are stored as their NUMBERS (flag enums with explicit bits); the rest as STRINGS, whose numbers carry no storage meaning.
        b.Property(e => e.WhenDays).HasConversion<int>().HasColumnName("when_days");
        b.Property(e => e.WhenParts).HasConversion<int>().HasColumnName("when_parts");
        b.Property(e => e.Format).HasConversion<string>().HasMaxLength(16).HasColumnName("format");
        b.Property(e => e.Arrangement).HasConversion<string>().HasMaxLength(16).HasColumnName("arrangement");
        b.Property(e => e.DemandCount).HasColumnName("demand_count");

        b.Property(e => e.Status).HasConversion<string>().HasMaxLength(16).HasColumnName("status");
        b.Property(e => e.PublishedAtUtc).HasColumnName("published_at");
        b.Property(e => e.ExpiresAtUtc).HasColumnName("expires_at");
        b.Property(e => e.ResolvedAtUtc).HasColumnName("resolved_at");

        // xmin-backed optimistic concurrency (ADR-0029): the expiry sweep and a host's withdrawal can load the SAME Open row in separate
        // scopes; the second writer's SaveChanges throws instead of overwriting the first.
        b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();

        b.HasIndex(nameof(TeacherSeekRequest.TenantId), nameof(TeacherSeekRequest.Discipline))
         .IsUnique()
         .HasFilter($"status = '{nameof(TeacherSeekRequestStatus.Open)}'")
         .HasDatabaseName(OpenDisciplineUniqueIndex);

        b.HasIndex(nameof(TeacherSeekRequest.Status), nameof(TeacherSeekRequest.ExpiresAtUtc))
         .HasDatabaseName("ix_teacher_seek_requests_status_expires");

        b.Ignore(e => e.When);
        b.Ignore(e => e.DomainEvents);
    }
}
