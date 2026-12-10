// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Queries;

// D52-J: «Основи віньяси · кроки · 8 учнів» — how many students each of an owner's plans has, in one read.
public sealed record GetStudentCountsForOwnerQuery(PlanOwner Owner);

public sealed class GetStudentCountsForOwnerQueryHandler
{
    private readonly IEnrollmentRepository _repository;
    public GetStudentCountsForOwnerQueryHandler(IEnrollmentRepository repository) => _repository = repository;

    public async Task<IReadOnlyDictionary<Guid, int>> HandleAsync(GetStudentCountsForOwnerQuery query, CancellationToken cancellationToken)
    {
        var counts = await _repository.CountStudentsByPlanAsync(query.Owner, cancellationToken).ConfigureAwait(false);
        return counts.ToDictionary(c => c.Key.Value, c => c.Value);
    }
}
