// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;

namespace FlowOS.Modules.LearningPaths.Application.Queries;

public sealed record PublishedStepDto(Guid StepId, int Order, string Title, bool IsRequired);

public sealed record PublishedLearningPathDto(
    Guid Id,
    string Slug,
    string Title,
    DateTimeOffset PublishedAt,
    IReadOnlyList<PublishedStepDto> Steps);

public sealed record GetPublishedLearningPathQuery(PlanOwner Owner, string Slug);

public sealed class GetPublishedLearningPathQueryHandler
{
    private readonly ILearningPathRepository _repository;
    public GetPublishedLearningPathQueryHandler(ILearningPathRepository repository) => _repository = repository;

    public async Task<PublishedLearningPathDto?> HandleAsync(
        GetPublishedLearningPathQuery query, CancellationToken cancellationToken)
    {
        var path = await _repository
            .FindBySlugAsync(query.Owner, query.Slug, cancellationToken)
            .ConfigureAwait(false);

        if (path is null || path.Status != LearningPathStatus.Published)
            return null;

        return new PublishedLearningPathDto(
            path.Id.Value,
            path.Slug,
            path.Title,
            path.PublishedAt!.Value,
            path.Steps
                .OrderBy(s => s.Order)
                .Select(s => new PublishedStepDto(s.Id.Value, s.Order, s.Title, s.IsRequired))
                .ToList());
    }
}
