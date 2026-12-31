// SPDX-License-Identifier: Apache-2.0
using System.Text.Json.Serialization;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Queries;

public sealed record StepProgressDto(Guid StepId, bool IsRequired, bool IsComplete, DateTimeOffset? CompletedAt)
{
    public static StepProgressDto From(StepProgress p) =>
        new(p.StepId.Value, p.IsRequired, p.IsComplete, p.CompletedAt);
}

public sealed record StudentEnrollmentView(
    Guid EnrollmentId,
    Guid LearningPathId,
    string Status,
    DateTimeOffset EnrolledAt,
    DateTimeOffset? CompletedAt,
    int TotalSteps,
    int CompletedSteps)
{
    public static StudentEnrollmentView From(Enrollment e) => new(
        e.Id.Value,
        e.LearningPathId.Value,
        e.Status.ToString(),
        e.EnrolledAt,
        e.CompletedAt,
        e.Progress.Count,
        e.Progress.Count(p => p.IsComplete));
}

// DEC-146 (item 5 is DEC-154's) — carries the subject as (id, kind), not a bare ClientId: a teacher-plan enrolment's subject is
// a platform actor, and handing its id out under the name ClientId is the ADR-0019 wrong-kind defect.
// SubjectKind trails with a Client default so every studio-side construction reads as it always did.
public sealed record EnrollmentProgressView(
    Guid EnrollmentId,
    Guid LearningPathId,
    Guid SubjectId,
    string Status,
    DateTimeOffset EnrolledAt,
    DateTimeOffset? CompletedAt,
    IReadOnlyList<StepProgressDto> Progress,
    EnrollmentSubjectKind SubjectKind = EnrollmentSubjectKind.Client,
    string Form = nameof(PathForm.Steps),
    int? LevelIndex = null,
    int LevelCount = 0,
    int HoursMinutes = 0)
{
    // It throws for a person's own enrolment, and the app's API writes the whole record (#13921).
    [JsonIgnore]
    public Guid ClientId => new EnrollmentSubject(SubjectKind, SubjectId).AsClientId();

    public static EnrollmentProgressView From(Enrollment e) => new(
        e.Id.Value,
        e.LearningPathId.Value,
        e.SubjectId,
        e.Status.ToString(),
        e.EnrolledAt,
        e.CompletedAt,
        e.Progress.Select(StepProgressDto.From).ToList(),
        e.SubjectKind,
        e.Form.ToString(),
        e.LevelIndex,
        e.LevelCount,
        e.HoursMinutes);
}
