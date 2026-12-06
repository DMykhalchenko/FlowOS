// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Configurations;

internal sealed class TeacherSeekResponseConfiguration : IEntityTypeConfiguration<TeacherSeekResponse>
{
    // One response per (request, teacher): the second half of the rule the command checks first.
    internal const string RequestTeacherUniqueIndex = "ux_teacher_seek_responses_request_teacher";

    public void Configure(EntityTypeBuilder<TeacherSeekResponse> b)
    {
        b.ToTable("teacher_seek_responses", "relationships");
        b.HasKey(e => e.Id);

        b.Property(e => e.Id)
         .HasConversion(id => id.Value, raw => TeacherSeekResponseId.From(raw))
         .HasColumnName("id");

        b.Property(e => e.TenantId)
         .HasConversion(id => id.Value, raw => new TenantId(raw))
         .HasColumnName("tenant_id");

        b.Property(e => e.RequestId)
         .HasConversion(id => id.Value, raw => TeacherSeekRequestId.From(raw))
         .HasColumnName("request_id");

        b.Property(e => e.TeacherId)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .HasColumnName("teacher_actor_id");

        b.Property(e => e.Kind).HasConversion<string>().HasMaxLength(16).HasColumnName("kind");
        b.Property(e => e.AtUtc).HasColumnName("at");

        b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();

        b.HasIndex(nameof(TeacherSeekResponse.RequestId), nameof(TeacherSeekResponse.TeacherId))
         .IsUnique()
         .HasDatabaseName(RequestTeacherUniqueIndex);

        b.HasIndex(nameof(TeacherSeekResponse.TeacherId), nameof(TeacherSeekResponse.Kind))
         .HasDatabaseName("ix_teacher_seek_responses_teacher_kind");

        b.Ignore(e => e.DomainEvents);
    }
}
