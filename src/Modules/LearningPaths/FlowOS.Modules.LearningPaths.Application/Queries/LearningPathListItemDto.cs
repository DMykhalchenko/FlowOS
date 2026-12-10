// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Queries;

public sealed record LearningPathListItemDto(
    Guid Id, string Slug, string Title, string Status, int StepCount,
    DateTimeOffset? PublishedAt, DateTimeOffset UpdatedAt,
    // D52-X44 (#11633) — how the plan shows progress, with the level names or the hours goal it needs: «Мої плани» draws a row by its form.
    string Form = nameof(PathForm.Steps), IReadOnlyList<string>? Levels = null, int? HoursGoalMinutes = null,
    // D52-J1 / D52-J5 (#12528) — the discipline(s) the plan teaches and, for a personal plan, the one student it is for.
    string? DisciplineKey = null, string? SecondDisciplineKey = null, EnrollmentSubject? Audience = null)
{
    public bool IsPersonal => Audience is not null;

    public static LearningPathListItemDto From(LearningPath p) => new(
        p.Id.Value, p.Slug, p.Title, p.Status.ToString(),
        p.Steps.Count, p.PublishedAt, p.UpdatedAt, p.Form.ToString(), p.Levels, p.HoursGoalMinutes, p.DisciplineKey, p.SecondDisciplineKey, p.Audience);
}
