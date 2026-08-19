// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.LearningPaths.Application.Queries;

public sealed record GetStudentEnrollmentsQuery(TenantId TenantId, Guid ClientId);

public sealed class GetStudentEnrollmentsQueryHandler
{
    private readonly IEnrollmentRepository _repository;
    public GetStudentEnrollmentsQueryHandler(IEnrollmentRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<StudentEnrollmentView>> HandleAsync(
        GetStudentEnrollmentsQuery query, CancellationToken cancellationToken)
    {
        var enrollments = await _repository
            .GetByClientAsync(query.TenantId, query.ClientId, cancellationToken)
            .ConfigureAwait(false);

        return enrollments.Select(StudentEnrollmentView.From).ToList();
    }
}
