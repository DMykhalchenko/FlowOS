using FlowOS.Modules.Relationships.Domain.Aggregates;

namespace FlowOS.Modules.Relationships.Application.Queries;

public sealed record StudentProfileDto(
    Guid Id,
    Guid ActorId,
    string DisplayName,
    string Status,
    IReadOnlyList<string> DisciplinePreferences,
    bool OnboardingSkipped)
{
    public bool IsOnboardingComplete => DisciplinePreferences.Count > 0;

    internal static StudentProfileDto From(StudentProfile profile) => new(
        profile.Id.Value,
        profile.ActorId.Value,
        profile.DisplayName,
        profile.Status.ToString(),
        profile.DisciplinePreferences,
        profile.OnboardingSkipped);
}
