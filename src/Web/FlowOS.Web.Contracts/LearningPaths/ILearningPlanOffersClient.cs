// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.LearningPaths;

/// <summary>Whose page the plans stand on: a teacher's (/p/{slug}) or a space's (/s/{slug}).</summary>
public enum PlanPageKind
{
    Teacher = 0,
    Space = 1,
}

/// <summary>#14065 — the published learning plans of a public page by its address, and starting one, for a screen with no server behind it.</summary>
public interface ILearningPlanOffersClient
{
    /// <summary>Null when this person is owed no such page.</summary>
    Task<IReadOnlyList<PublicPlanView>?> GetAsync(PlanPageKind page, string slug, PlatformActorId viewer, CancellationToken cancellationToken);

    /// <summary>
    /// Puts the person on the plan and answers their enrolment; a plan they are already on answers the one they have, so a repeated press starts once. Null as above.
    /// Throws the domain's own code when the plan is not published any more or is the person's own.
    /// </summary>
    Task<StartedLearningPlan?> StartAsync(PlanPageKind page, string slug, Guid planId, PlatformActorId student, CancellationToken cancellationToken);
}

public sealed record StartedLearningPlan(Guid EnrollmentId);
