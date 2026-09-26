// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Queries;

public sealed record GetStudentEnrollmentsQuery(PlanOwner Owner, EnrollmentSubject Subject);

public sealed class GetStudentEnrollmentsQueryHandler
{
    private readonly IEnrollmentRepository _repository;
    public GetStudentEnrollmentsQueryHandler(IEnrollmentRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<StudentEnrollmentView>> HandleAsync(
        GetStudentEnrollmentsQuery query, CancellationToken cancellationToken)
    {
        var enrollments = await _repository
            .GetBySubjectAsync(query.Owner, query.Subject, cancellationToken)
            .ConfigureAwait(false);

        return enrollments.Select(StudentEnrollmentView.From).ToList();
    }
}
