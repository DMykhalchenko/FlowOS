// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Queries;

// #5246 — EnrollmentDetail's own step list needs the curriculum's steps BY ID, regardless of status: an
// enrolled student's progress must not disappear because the studio later archived the path (Archive
// carries no rule against an existing enrollment continuing). GetPublishedLearningPathQuery cannot serve
// this — it takes a SLUG, not an id, and refuses anything but Published. Reuses PublishedStepDto's shape;
// same fields, a different filter.
public sealed record GetLearningPathStepsQuery(TenantId TenantId, LearningPathId LearningPathId);

public sealed class GetLearningPathStepsQueryHandler
{
    private readonly ILearningPathRepository _repository;
    public GetLearningPathStepsQueryHandler(ILearningPathRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<PublishedStepDto>?> HandleAsync(
        GetLearningPathStepsQuery query, CancellationToken cancellationToken)
    {
        var path = await _repository
            .FindAsync(query.LearningPathId, query.TenantId, cancellationToken)
            .ConfigureAwait(false);

        return path?.Steps
            .OrderBy(s => s.Order)
            .Select(s => new PublishedStepDto(s.Id.Value, s.Order, s.Title, s.IsRequired))
            .ToList();
    }
}
