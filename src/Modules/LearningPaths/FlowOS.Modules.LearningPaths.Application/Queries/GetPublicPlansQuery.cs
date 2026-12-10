// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Queries;

/// <summary>A step as a visitor reads it: its title and how it closes (D52-J5) — by hand, by a class of a discipline, or by a class of one series.</summary>
public sealed record PublicPlanStepDto(Guid StepId, int Order, string Title, string? DisciplineKey, Guid? SeriesId);

/// <summary>
/// A published plan anyone may start (boards PublicProfilePlans, PublicPlanStart). It names no student: <see cref="StudentCount"/> is the count
/// the list row shows («8 учнів»), never who they are.
/// </summary>
public sealed record PublicPlanDto(
    Guid Id,
    string Slug,
    string Title,
    PathForm Form,
    string? DisciplineKey,
    int LevelCount,
    int? HoursGoalMinutes,
    int StudentCount,
    IReadOnlyList<PublicPlanStepDto> Steps);

/// <summary>D52-J (#12528): the published plans of one owner that a visitor may start — a personal plan (D52-X77) never appears, to anyone.</summary>
public sealed record GetPublicPlansQuery(PlanOwner Owner);

public sealed class GetPublicPlansQueryHandler
{
    private readonly ILearningPathRepository _paths;
    private readonly IEnrollmentRepository _enrollments;

    public GetPublicPlansQueryHandler(ILearningPathRepository paths, IEnrollmentRepository enrollments)
    {
        _paths = paths;
        _enrollments = enrollments;
    }

    public async Task<IReadOnlyList<PublicPlanDto>> HandleAsync(GetPublicPlansQuery query, CancellationToken cancellationToken)
    {
        var plans = (await _paths.GetAllByOwnerAsync(query.Owner, cancellationToken).ConfigureAwait(false))
            .Where(p => p.Status == LearningPathStatus.Published && !p.IsPersonal)
            .OrderBy(p => p.PublishedAt)
            .ThenBy(p => p.Title, StringComparer.Ordinal)
            .ToList();
        if (plans.Count == 0)
            return [];

        var counts = await _enrollments.CountStudentsByPlanAsync(query.Owner, cancellationToken).ConfigureAwait(false);
        return [.. plans.Select(p => new PublicPlanDto(
            p.Id.Value,
            p.Slug,
            p.Title,
            p.Form,
            p.DisciplineKey,
            p.Levels.Count,
            p.HoursGoalMinutes,
            counts.TryGetValue(p.Id, out var students) ? students : 0,
            [.. p.Steps.OrderBy(s => s.Order).Select(s => new PublicPlanStepDto(s.Id.Value, s.Order, s.Title, s.DisciplineKey, s.SeriesId))]))];
    }
}
