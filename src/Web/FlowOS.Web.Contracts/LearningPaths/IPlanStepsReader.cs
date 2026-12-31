// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Web.LearningPaths;

// What the sheet of a person's plan reads of the plan itself (#13921): apart from ILearningPathClient, whose other work is the author's and has no place in the app.
public interface IPlanStepsReader
{
    // The steps BY ID, any status, so an archived path's existing enrollments keep their progress view (#5246). Null when the path itself no longer exists.
    // PlanOwner, not TenantId (#6306): a teacher-plan enrollment has no tenant.
    Task<IReadOnlyList<PublishedStepDto>?> GetStepsAsync(PlanOwner owner, Guid learningPathId, CancellationToken cancellationToken);
}
