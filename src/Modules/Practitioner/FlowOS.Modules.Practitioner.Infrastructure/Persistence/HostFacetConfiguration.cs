// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.HostFacet;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using System.Text.Json;

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence;

internal sealed class HostFacetConfiguration : IEntityTypeConfiguration<HostFacetActivation>
{
    private static readonly JsonSerializerOptions JsonOptions = new();

    public void Configure(EntityTypeBuilder<HostFacetActivation> b)
    {
        b.ToTable("host_facet_activations", "practitioner");
        b.HasKey(x => x.Id);

        b.Property(x => x.Id)
         .HasConversion(id => id.Value, raw => new HostFacetActivationId(raw))
         .HasColumnName("id");

        b.Property(x => x.HostActorId)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .HasColumnName("host_actor_id");

        b.Property(x => x.ActivatedAt).HasColumnName("activated_at");
        b.Property(x => x.Status).HasColumnName("status");

        // Optional geo-metadata stored as JSONB (nullable struct — serialized as {"Latitude":x,"Longitude":y}).
        // RES-003: point in space only, no path or duration.
        b.Property(x => x.Location)
         .HasConversion(
             v => v.HasValue ? JsonSerializer.Serialize(v.Value, JsonOptions) : null,
             s => string.IsNullOrEmpty(s) ? default(GeoCoordinates?) : JsonSerializer.Deserialize<GeoCoordinates>(s, JsonOptions))
         .HasColumnName("location")
         .HasColumnType("jsonb")
         .IsRequired(false);
        b.Property(x => x.Location)
         .Metadata.SetValueComparer(new ValueComparer<GeoCoordinates?>(
             (a, b) => a.Equals(b),
             v => v.HasValue ? v.Value.GetHashCode() : 0,
             v => v));

        // RES-010: ≥2 distinct confirmers. Stored as a PostgreSQL uuid[] array via the
        // private backing field _confirmerIds. EF Core 10 PrimitiveCollection maps it directly.
        b.PrimitiveCollection<List<Guid>>("_confirmerIds")
         .HasColumnName("confirmer_ids")
         .HasColumnType("uuid[]")
         .Metadata.SetValueComparer(new ValueComparer<List<Guid>>(
             (a, b) => a != null && b != null && a.SequenceEqual(b),
             v => v.Aggregate(0, (h, g) => HashCode.Combine(h, g.GetHashCode())),
             v => new List<Guid>(v)));

        b.Ignore(x => x.DomainEvents);
        b.Ignore(x => x.IsPresenceConfirmed);

        b.HasIndex(x => x.HostActorId).HasDatabaseName("ix_host_facet_activations_host_actor_id");
    }
}
