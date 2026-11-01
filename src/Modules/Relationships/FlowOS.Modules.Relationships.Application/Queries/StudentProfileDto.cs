// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Relationships.Domain.Aggregates;

namespace FlowOS.Modules.Relationships.Application.Queries;

public sealed record StudentProfileDto(
    Guid Id,
    Guid ActorId,
    string DisplayName,
    string Status,
    IReadOnlyList<string> DisciplinePreferences,
    bool OnboardingSkipped,
    string? Location,
    DateTimeOffset CreatedAtUtc,
    string TeacherContactDisclosureKind = "None",
    string? DisclosedTeacherPhone = null,
    string? DisclosedTeacherEmail = null,
    bool ShareContactPhone = false,
    bool ShareContactEmail = false)
{
    public bool IsOnboardingComplete => DisciplinePreferences.Count > 0;

    internal static StudentProfileDto From(StudentProfile profile) => new(
        profile.Id.Value,
        profile.ActorId.Value,
        profile.DisplayName,
        profile.Status.ToString(),
        profile.DisciplinePreferences,
        profile.OnboardingSkipped,
        profile.Location?.City,
        profile.CreatedAtUtc,
        profile.TeacherContactDisclosureKind.ToString(),
        profile.DisclosedTeacherPhone?.Value,
        profile.DisclosedTeacherEmail?.Value,
        profile.ShareContactPhone,
        profile.ShareContactEmail);
}
