// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.LearningPaths.Domain.Aggregates;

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

public sealed record EnrollmentProgressView(
    Guid EnrollmentId,
    Guid LearningPathId,
    Guid ClientId,
    string Status,
    DateTimeOffset EnrolledAt,
    DateTimeOffset? CompletedAt,
    IReadOnlyList<StepProgressDto> Progress)
{
    public static EnrollmentProgressView From(Enrollment e) => new(
        e.Id.Value,
        e.LearningPathId.Value,
        e.ClientId,
        e.Status.ToString(),
        e.EnrolledAt,
        e.CompletedAt,
        e.Progress.Select(StepProgressDto.From).ToList());
}
