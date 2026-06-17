using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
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

        b.Property(x => x.DisplayName).HasColumnName("display_name").HasMaxLength(200);
        b.Property(x => x.Status).HasColumnName("status");

        b.Property(x => x.DisciplinePreferences)
         .HasColumnName("discipline_preferences")
         .HasColumnType("jsonb")
         .HasConversion(
             list => JsonSerializer.Serialize(list, JsonOptions),
             json => DeserializeDisciplinePreferences(json))
         .HasDefaultValueSql("'[]'::jsonb");

        b.Property(x => x.OnboardingSkipped)
         .HasColumnName("onboarding_skipped")
         .HasDefaultValue(false);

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
