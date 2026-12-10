// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Queries;

public sealed record PathStepDto(
    Guid Id, int Order, string Title, Guid? ContentPageId, Guid? ClassTypeId, bool IsRequired, string? DisciplineKey = null, Guid? SeriesId = null)
{
    public static PathStepDto From(PathStep step) => new(
        step.Id.Value, step.Order, step.Title, step.ContentPageId, step.ClassTypeId, step.IsRequired, step.DisciplineKey, step.SeriesId);
}

// The editor's own read (#5244) — LearningPathListItemDto's StepCount is enough for the feed cell, but
// the editor needs every step's own fields (title, pickers, required) to render and mutate them, and the
// exact Id RemoveStep/ReorderSteps address. Returned by every command that touches a path, so the editor
// re-renders from the same shape after Create/AddStep/RemoveStep/ReorderSteps/Publish/Unpublish/Archive —
// one DTO, not a per-action bespoke result.
public sealed record LearningPathDetailDto(
    Guid Id, string Slug, string Title, string Status,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, DateTimeOffset? PublishedAt,
    IReadOnlyList<PathStepDto> Steps,
    string Form = nameof(PathForm.Steps),
    IReadOnlyList<string>? Levels = null,
    int? HoursGoalMinutes = null,
    bool IsFormLocked = false,
    string? DisciplineKey = null,
    string? SecondDisciplineKey = null,
    EnrollmentSubject? Audience = null)
{
    public bool IsPersonal => Audience is not null;

    public static LearningPathDetailDto From(LearningPath p) => new(
        p.Id.Value, p.Slug, p.Title, p.Status.ToString(),
        p.CreatedAt, p.UpdatedAt, p.PublishedAt,
        [.. p.Steps.OrderBy(s => s.Order).Select(PathStepDto.From)],
        p.Form.ToString(), p.Levels, p.HoursGoalMinutes, p.IsFormLocked, p.DisciplineKey, p.SecondDisciplineKey, p.Audience);
}
