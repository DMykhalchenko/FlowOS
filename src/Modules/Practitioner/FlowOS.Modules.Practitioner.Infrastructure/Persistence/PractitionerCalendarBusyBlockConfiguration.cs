// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence;

internal sealed class PractitionerCalendarBusyBlockConfiguration : IEntityTypeConfiguration<PractitionerCalendarBusyBlock>
{
    public void Configure(EntityTypeBuilder<PractitionerCalendarBusyBlock> b)
    {
        b.ToTable("practitioner_calendar_busy_blocks", "practitioner");
        b.HasKey(x => x.Id);

        b.Property(x => x.Id).HasColumnName("id");

        b.Property(x => x.ActorId)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .HasColumnName("actor_id");

        b.Property(x => x.PractitionerIntegrationId)
         .HasConversion(id => id.Value, raw => PractitionerIntegrationId.From(raw))
         .HasColumnName("practitioner_integration_id");

        b.Property(x => x.StartUtc).HasColumnName("start_utc");
        b.Property(x => x.EndUtc).HasColumnName("end_utc");
        b.Property(x => x.DetectedAtUtc).HasColumnName("detected_at_utc");

        // Range query support: "what busy blocks overlap this window for this integration".
        b.HasIndex(
             nameof(PractitionerCalendarBusyBlock.PractitionerIntegrationId),
             nameof(PractitionerCalendarBusyBlock.StartUtc),
             nameof(PractitionerCalendarBusyBlock.EndUtc))
         .HasDatabaseName("ix_practitioner_calendar_busy_blocks_integration_start_end");
    }
}
