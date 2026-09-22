// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Queries;

// The studio's own read: LearningPathDetail's progress section (component-canon §6b, §5241 — "who is
// enrolled, and how far they have gotten"). Named in the canon spec before this query existed; this is
// its wiring. Not the student's own GetStudentEnrollmentsQuery/GetEnrollmentProgressQuery — those answer
// "what am I enrolled in", this answers "who is enrolled in THIS path".
public sealed record GetEnrollmentsForLearningPathQuery(TenantId TenantId, LearningPathId LearningPathId);

public sealed class GetEnrollmentsForLearningPathQueryHandler
{
    private readonly IEnrollmentRepository _repository;
    public GetEnrollmentsForLearningPathQueryHandler(IEnrollmentRepository repository) => _repository = repository;

    // Returns EnrollmentProgressView, not StudentEnrollmentView: the review sheet needs each step's
    // IsRequired flag to compute "required-steps-complete over required-steps-total" (LearningPathDetail
    // spec — the same gate Enrollment.MarkStepComplete itself uses), which StudentEnrollmentView's plain
    // TotalSteps/CompletedSteps ints (unfiltered by IsRequired) cannot express.
    public async Task<IReadOnlyList<EnrollmentProgressView>> HandleAsync(
        GetEnrollmentsForLearningPathQuery query, CancellationToken cancellationToken)
    {
        var enrollments = await _repository
            .GetByLearningPathAsync(query.TenantId, query.LearningPathId, cancellationToken)
            .ConfigureAwait(false);

        return enrollments.Select(EnrollmentProgressView.From).ToList();
    }
}
