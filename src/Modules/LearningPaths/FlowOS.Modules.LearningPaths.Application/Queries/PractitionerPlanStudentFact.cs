// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Queries;

// #10290 — a person enrolled in one of a teacher's own plans is that teacher's student. Any status counts: a completed or withdrawn
// enrollment is still where the points of a teacher plan were earned. Kind-qualified on both sides (ADR-0019), so a studio's client
// whose Guid equals the actor's is not matched.
public sealed class PractitionerPlanStudentFact : IPractitionerStudentFact
{
    private readonly IEnrollmentRepository _enrollments;

    public PractitionerPlanStudentFact(IEnrollmentRepository enrollments) => _enrollments = enrollments;

    public async Task<bool> HoldsAsync(PlatformActorId practitioner, PlatformActorId student, CancellationToken cancellationToken)
        => (await _enrollments.GetBySubjectAsync(
                PlanOwner.Practitioner(practitioner), EnrollmentSubject.OfActor(student), cancellationToken).ConfigureAwait(false))
            .Count > 0;
}
