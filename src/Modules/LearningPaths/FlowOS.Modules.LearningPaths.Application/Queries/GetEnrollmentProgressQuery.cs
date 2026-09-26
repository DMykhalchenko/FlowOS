// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Queries;

public sealed record GetEnrollmentProgressQuery(PlanOwner Owner, EnrollmentId EnrollmentId);

public sealed class GetEnrollmentProgressQueryHandler
{
    private readonly IEnrollmentRepository _repository;
    public GetEnrollmentProgressQueryHandler(IEnrollmentRepository repository) => _repository = repository;

    public async Task<EnrollmentProgressView> HandleAsync(
        GetEnrollmentProgressQuery query, CancellationToken cancellationToken)
    {
        var enrollment = await _repository
            .FindAsync(query.EnrollmentId, query.Owner, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException("enrollment.not_found");

        return EnrollmentProgressView.From(enrollment);
    }
}
