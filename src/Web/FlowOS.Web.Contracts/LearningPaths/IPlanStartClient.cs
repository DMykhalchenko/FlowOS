// SPDX-License-Identifier: Apache-2.0
using ClientOrigin = FlowOS.Modules.CRM.Domain.ValueObjects.ClientOrigin;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.LearningPaths.Application.Commands;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Web.Booking;

namespace FlowOS.Web.LearningPaths;

/// <summary>How a step of a public plan closes (D52-J5), as the visitor reads it: «вручну», «будь-яке заняття з віньяси», «серія · вт, чт 19:00».</summary>
public enum PublicStepClosing
{
    Manual = 0,
    Discipline = 1,
    Series = 2,
}

/// <summary>A step of a public plan. <see cref="SeriesWhen"/> is null when the series has no class ahead any more.</summary>
public sealed record PublicPlanStepView(string Title, PublicStepClosing Closing, string? DisciplineName, string? SeriesWhen);

/// <summary>A published plan on /p or /s (boards PublicProfilePlans, PublicPlanStart). Names no student — <see cref="StudentCount"/> is a count.</summary>
public sealed record PublicPlanView(
    Guid Id,
    string Slug,
    string Title,
    PathForm Form,
    string? DisciplineName,
    // The discipline's element (wood, fire…) for the row's dot, as the owner's own list draws it; null when the plan names no discipline.
    string? DisciplineElement,
    int LevelCount,
    int? HoursGoalMinutes,
    int StudentCount,
    IReadOnlyList<PublicPlanStepView> Steps);

public interface IPlanStartClient
{
    Task<IReadOnlyList<PublicPlanView>> GetPlansAsync(PlanOwner owner, CancellationToken cancellationToken);

    /// <summary>
    /// D52-J (#12528): the signed-in visitor starts a published plan by themselves and gets the id of their enrolment in it. A plan they are already
    /// on answers that enrolment, so «Почати» pressed twice lands on the same card in «Навчання».
    /// </summary>
    Task<Guid> StartAsync(PlanOwner owner, Guid planId, PlatformActorId student, CancellationToken cancellationToken);
}
