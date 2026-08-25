// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Feeds;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Feeds;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence;

internal sealed class PractitionerFeedTokenConfiguration : IEntityTypeConfiguration<PractitionerFeedToken>
{
    public void Configure(EntityTypeBuilder<PractitionerFeedToken> b)
    {
        b.ToTable("practitioner_feed_tokens", "practitioner");
        b.HasKey(x => x.Id);

        b.Property(x => x.Id)
         .HasConversion(id => id.Value, raw => PractitionerFeedTokenId.From(raw))
         .HasColumnName("id");

        // IPlatformOwned — the feed follows the person across every studio; no TenantId column.
        b.Property(x => x.ActorId)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .HasColumnName("actor_id");

        b.Property(x => x.Kind)
         .HasConversion<string>()
         .HasColumnName("kind");

        b.Property(x => x.TokenValue)
         .HasConversion(v => v.Value, raw => FeedTokenValue.From(raw))
         .HasColumnName("token_value");

        b.Property(x => x.IssuedAt).HasColumnName("issued_at");
        b.Property(x => x.RotatedAt).HasColumnName("rotated_at");
        b.Property(x => x.DisabledAt).HasColumnName("disabled_at");

        // INV-INT-007 — token opacity is a domain-level invariant (FeedTokenValue.From); this index makes
        // it a storage-level guarantee too: no two rows, active or disabled, ever share a token value.
        b.HasIndex(x => x.TokenValue).IsUnique().HasDatabaseName("ix_practitioner_feed_tokens_token_value");

        // One row per (actor, kind) — Issue/Reactivate never create a second row for the same feed.
        b.HasIndex(x => new { x.ActorId, x.Kind })
         .IsUnique()
         .HasDatabaseName("ix_practitioner_feed_tokens_actor_id_kind");

        b.Ignore(x => x.DomainEvents);
    }
}
