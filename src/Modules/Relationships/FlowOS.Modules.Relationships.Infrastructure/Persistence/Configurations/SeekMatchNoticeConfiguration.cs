// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Configurations;

internal sealed class SeekMatchNoticeConfiguration : IEntityTypeConfiguration<SeekMatchNotice>
{
    public void Configure(EntityTypeBuilder<SeekMatchNotice> b)
    {
        b.ToTable("seek_match_notices", "relationships");
        b.HasKey(e => e.Id);

        b.Property(e => e.Id)
         .HasConversion(id => id.Value, raw => SeekMatchNoticeId.From(raw))
         .HasColumnName("id");
        b.Property(e => e.StudentId)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .HasColumnName("student_actor_id");
        b.Property(e => e.NotifiedAtUtc).HasColumnName("notified_at");

        b.OwnsMany(e => e.Items, item =>
        {
            item.ToTable("seek_match_notice_items", "relationships");
            item.WithOwner().HasForeignKey("NoticeId");
            item.Property<SeekMatchNoticeId>("NoticeId").HasColumnName("notice_id");
            item.Property(i => i.Request)
                .HasConversion(id => id.Value, raw => SessionInterestRequestId.From(raw))
                .HasColumnName("request_id");
            item.Property(i => i.Offer).HasColumnName("offer_id");
            item.Property(i => i.SlotId).HasColumnName("slot_id");
            item.HasKey("NoticeId", nameof(SeekNoticeItem.Offer));
        });
        b.Navigation(e => e.Items).UsePropertyAccessMode(PropertyAccessMode.Field);

        b.HasIndex(nameof(SeekMatchNotice.StudentId), nameof(SeekMatchNotice.NotifiedAtUtc))
         .HasDatabaseName("ix_seek_match_notices_student_notified");

        b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();

        b.Ignore(e => e.ActorId);
        b.Ignore(e => e.DomainEvents);
    }
}
