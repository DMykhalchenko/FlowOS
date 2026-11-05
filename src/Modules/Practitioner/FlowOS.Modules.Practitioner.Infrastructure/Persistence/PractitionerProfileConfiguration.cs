// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using System.Text.Json;

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence;

internal sealed class PractitionerProfileConfiguration : IEntityTypeConfiguration<PractitionerProfile>
{
    private static readonly JsonSerializerOptions JsonOptions = new();

    public void Configure(EntityTypeBuilder<PractitionerProfile> b)
    {
        b.ToTable("practitioner_profiles", "practitioner");
        b.HasKey(x => x.Id);

        b.Property(x => x.Id)
         .HasConversion(id => id.Value, raw => PractitionerProfileId.From(raw))
         .HasColumnName("id");

        b.Property(x => x.ActorId)
         .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
         .HasColumnName("actor_id");

        b.Property(x => x.DisplayName).HasColumnName("display_name").HasMaxLength(ProfileDisplayName.MaxLength);
        b.Property(x => x.Status).HasColumnName("status");

        b.Property(x => x.Location)
         .HasConversion(
             location => location.HasValue ? location.Value.City : null,
             raw => string.IsNullOrWhiteSpace(raw) ? null : new Location(raw))
         .HasColumnName("location")
         .HasMaxLength(120);

        b.Property(x => x.Bio)
         .HasConversion(
             bio => bio.HasValue ? bio.Value.Text : null,
             raw => string.IsNullOrWhiteSpace(raw) ? null : new PractitionerBio(raw))
         .HasColumnName("bio")
         .HasMaxLength(PractitionerBio.MaxLength);

        // #2818 — the owner-declared practice-start year, stored as a nullable int (null = not declared).
        b.Property(x => x.PracticeSince)
         .HasConversion(
             ps => ps.HasValue ? ps.Value.Year : (int?)null,
             raw => raw.HasValue ? new PracticeSince(raw.Value) : (PracticeSince?)null)
         .HasColumnName("practice_since_year");

        // #6311 — .ValueGeneratedNever() is load-bearing: .HasDefaultValue() alone would coalesce an
        // explicit 0 to the default on insert (the same trap TenantCancellationWindowPersistenceTests caught).
        b.Property(x => x.CancellationWindowHours)
         .HasColumnName("cancellation_window_hours")
         .HasDefaultValue(PractitionerProfile.DefaultCancellationWindowHours)
         .ValueGeneratedNever();

        // #6957 / DEC-165 — format persisted as a string, like ScheduleSlot.Format.
        b.Property(x => x.DefaultClassFormat).HasColumnName("default_class_format").HasMaxLength(16).HasConversion<string>();
        b.Property(x => x.DefaultMeetingLink).HasColumnName("default_meeting_link").HasMaxLength(MeetingLink.MaxLength);

        // #3310 — the practitioner's designated default gallery photo, stored as the bare media key
        // (null = undesignated). A plain column, not part of the gallery jsonb: the gallery array is a
        // list of refs, and folding a "which one is default" flag into it would make the invariant
        // "at most one" something the serializer could break.
        b.Property(x => x.DefaultGalleryItem)
         .HasConversion(
             item => item.HasValue ? item.Value.Key : null,
             raw => string.IsNullOrWhiteSpace(raw) ? null : (MediaRef?)MediaRef.From(raw))
         .HasColumnName("default_gallery_ref")
         .HasMaxLength(200);

        b.Property(x => x.CreatedAtUtc).HasColumnName("created_at_utc");

        b.Property(x => x.Slug)
         .HasConversion(slug => slug.Value, raw => PractitionerSlug.FromStored(raw))
         .HasColumnName("slug")
         .HasMaxLength(60);

        b.HasIndex(nameof(PractitionerProfile.Slug))
         .IsUnique()
         .HasDatabaseName("ix_practitioner_profiles_slug");

        var galleryProp = b.Property(x => x.Gallery)
         .HasConversion(
             gallery => JsonSerializer.Serialize(gallery.Select(g => g.Key).ToArray(), JsonOptions),
             json => DeserializeGallery(json))
         .HasColumnName("gallery")
         .HasColumnType("jsonb");
        galleryProp.Metadata.SetValueComparer(new ValueComparer<IReadOnlyCollection<MediaRef>>(
            (a, b) => a != null && b != null && a.SequenceEqual(b),
            v => v.Aggregate(0, (h, g) => HashCode.Combine(h, g.GetHashCode())),
            v => (IReadOnlyCollection<MediaRef>)v.ToList()));

        // PractitionerDiscipline is a readonly record struct — serialize as JSON array.
        // Element is stored as a string for readability; legacy rows without an element default to Wood.
        var disciplinesProp = b.Property(x => x.Disciplines)
         .HasConversion(
             disciplines => JsonSerializer.Serialize(
                 disciplines.Select(d => new { d.Name, d.Category, Element = d.Element.ToString(), d.IsMain, d.SinceYear, d.Credential, d.IsOwn }).ToArray(),
                 JsonOptions),
             json => DeserializeDisciplines(json))
         .HasColumnName("disciplines")
         .HasColumnType("jsonb");
        disciplinesProp.Metadata.SetValueComparer(new ValueComparer<IReadOnlyCollection<PractitionerDiscipline>>(
            (a, b) => a != null && b != null && a.SequenceEqual(b),
            v => v.Aggregate(0, (h, d) => HashCode.Combine(h, d.GetHashCode())),
            v => (IReadOnlyCollection<PractitionerDiscipline>)v.ToList()));

        // #5514 — the practitioner's own social links, same jsonb shape as the two collections above.
        // The network is written BY NAME, never by ordinal: a name survives a member being inserted into
        // SocialNetwork's canon order, an ordinal would silently relabel every stored row.
        var socialProp = b.Property(x => x.SocialLinks)
         .HasConversion(
             links => JsonSerializer.Serialize(
                 links.Select(l => new { Network = l.Network.ToString(), l.Url }).ToArray(),
                 JsonOptions),
             json => DeserializeSocialLinks(json))
         .HasColumnName("social_links")
         .HasColumnType("jsonb");
        socialProp.Metadata.SetValueComparer(new ValueComparer<IReadOnlyCollection<SocialLink>>(
            (a, b) => a != null && b != null && a.SequenceEqual(b),
            v => v.Aggregate(0, (h, l) => HashCode.Combine(h, l.GetHashCode())),
            v => (IReadOnlyCollection<SocialLink>)v.ToList()));

        // «Для кого» (#9311): catalogue keys, a plain jsonb array of strings.
        var audiencesProp = b.Property(x => x.Audiences)
         .HasConversion(
             keys => JsonSerializer.Serialize(keys.ToArray(), JsonOptions),
             json => DeserializeAudiences(json))
         .HasColumnName("audiences")
         .HasColumnType("jsonb");
        audiencesProp.Metadata.SetValueComparer(new ValueComparer<IReadOnlyCollection<string>>(
            (a, b) => a != null && b != null && a.SequenceEqual(b),
            v => v.Aggregate(0, (h, k) => HashCode.Combine(h, k.GetHashCode())),
            v => (IReadOnlyCollection<string>)v.ToList()));

        b.Ignore(x => x.DomainEvents);

        b.HasIndex(nameof(PractitionerProfile.ActorId))
         .IsUnique()
         .HasDatabaseName("ix_practitioner_profiles_actor_id");
    }

    private static IReadOnlyCollection<PractitionerDiscipline> DeserializeDisciplines(string json)
    {
        var raw = JsonSerializer.Deserialize<DisciplineJson[]>(json, JsonOptions)!;
        var result = new List<PractitionerDiscipline>(raw.Length);
        foreach (var d in raw)
        {
            var element = Enum.TryParse<DisciplineElement>(d.Element, out var parsed) ? parsed : DisciplineElement.Wood;
            result.Add(new PractitionerDiscipline(d.Name, d.Category, element, d.IsMain ?? false, d.SinceYear, d.Credential, d.IsOwn ?? false));
        }
        return result;
    }

    // A row whose network name is no longer known, or whose URL no longer parses, is DROPPED rather than
    // failing the whole profile read: this is decorative, unverified, self-declared data on an aggregate
    // that also carries the practitioner's identity, and one bad link must not make the profile
    // unloadable. Nothing else on this page behaves differently when a link is missing.
    private static IReadOnlyCollection<SocialLink> DeserializeSocialLinks(string json)
    {
        if (string.IsNullOrWhiteSpace(json) || json == "null" || json == "{}")
            return [];

        var raw = JsonSerializer.Deserialize<SocialLinkJson[]>(json, JsonOptions)!;
        var result = new List<SocialLink>(raw.Length);
        foreach (var l in raw)
        {
            if (Enum.TryParse<SocialNetwork>(l.Network, out var network)
                && SocialLink.TryCreate(network, l.Url, out var link))
            {
                result.Add(link);
            }
        }

        result.Sort((a, b) => a.Network.CompareTo(b.Network));
        return result;
    }

    private static IReadOnlyCollection<string> DeserializeAudiences(string json)
    {
        if (string.IsNullOrWhiteSpace(json) || json == "null" || json == "{}")
            return [];

        return JsonSerializer.Deserialize<string[]>(json, JsonOptions)!.Where(k => !string.IsNullOrWhiteSpace(k)).ToList();
    }

    private static IReadOnlyCollection<MediaRef> DeserializeGallery(string json)
    {
        if (string.IsNullOrWhiteSpace(json) || json == "null" || json == "{}")
            return [];

        var keys = JsonSerializer.Deserialize<string[]>(json, JsonOptions)!;
        return keys.Where(k => !string.IsNullOrWhiteSpace(k)).Select(MediaRef.From).ToList();
    }

    private sealed class SocialLinkJson
    {
        public string Network { get; set; } = null!;
        public string Url { get; set; } = null!;
    }

    private sealed class DisciplineJson
    {
        public string Name { get; set; } = null!;
        public string Category { get; set; } = null!;
        public string? Element { get; set; }
        public bool? IsMain { get; set; }
        public int? SinceYear { get; set; }
        public string? Credential { get; set; }
        public bool? IsOwn { get; set; }
    }
}
