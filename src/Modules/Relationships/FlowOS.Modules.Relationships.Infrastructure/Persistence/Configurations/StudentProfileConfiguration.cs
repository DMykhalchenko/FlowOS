// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence.Configurations;

internal sealed class StudentProfileConfiguration : IEntityTypeConfiguration<StudentProfile>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public void Configure(EntityTypeBuilder<StudentProfile> b)
    {
        b.ToTable("student_profiles", "relationships");
        b.HasKey(x => x.Id);

        b.Property(x => x.Id)
         .HasConversion(id => id.Value, raw => StudentProfileId.From(raw))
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

        b.Property(x => x.CreatedAtUtc).HasColumnName("created_at_utc");

        var disciplinePreferencesProp = b.Property(x => x.DisciplinePreferences)
         .HasColumnName("discipline_preferences")
         .HasColumnType("jsonb")
         .HasConversion(
             list => JsonSerializer.Serialize(list, JsonOptions),
             json => DeserializeDisciplinePreferences(json))
         .HasDefaultValueSql("'[]'::jsonb");
        // Value comparer so EF tracks element-level edits (a converted collection without one is
        // compared by reference → updates can be missed). Mirrors PractitionerProfile.Disciplines.
        disciplinePreferencesProp.Metadata.SetValueComparer(new ValueComparer<IReadOnlyList<string>>(
            (a, c) => a != null && c != null && a.SequenceEqual(c),
            v => v.Aggregate(0, (h, s) => HashCode.Combine(h, s.GetHashCode())),
            v => (IReadOnlyList<string>)v.ToList()));

        b.Property(x => x.OnboardingSkipped)
         .HasColumnName("onboarding_skipped")
         .HasDefaultValue(false);

        // DEC-391 — the choice per channel; the value is the account's, read where it is shown.
        b.Property(p => p.ShareContactPhone).HasColumnName("share_contact_phone").IsRequired();
        b.Property(p => p.ShareContactEmail).HasColumnName("share_contact_email").IsRequired();
        // D52-V1 — the same choice for spaces. The default of an existing row lives in the migration only: a model default of true would swallow an explicit false (EF reads false as unset).
        b.Property(p => p.ShareContactPhoneWithSpaces).HasColumnName("share_contact_phone_with_spaces").IsRequired();
        b.Property(p => p.ShareContactEmailWithSpaces).HasColumnName("share_contact_email_with_spaces").IsRequired();

        // DEC-422 item 7 — the one-time offer. null = never offered. A STRING, stated here: the numbers carry no storage meaning. No model default, no migration default: null is the value of every existing row.
        b.Property(p => p.ContactOffer)
         .HasConversion<string>()
         .HasMaxLength(16)
         .HasColumnName("contact_offer");
        b.Property(p => p.ContactOfferedAtUtc).HasColumnName("contact_offered_at");

        b.HasIndex(nameof(StudentProfile.ActorId))
         .IsUnique()
         .HasDatabaseName("ix_student_profiles_actor_id");

        b.Ignore(x => x.DomainEvents);
        b.Ignore(x => x.IsOnboardingComplete);
    }

    private static IReadOnlyList<string> DeserializeDisciplinePreferences(string json)
    {
        var result = JsonSerializer.Deserialize<string[]>(json, JsonOptions);
        return result ?? [];
    }
}
