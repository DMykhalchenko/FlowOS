// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;

namespace FlowOS.Modules.LearningPaths.Application.Queries;

public sealed record GetOwnedLearningPathsQuery(
    PlanOwner Owner,
    LearningPathStatus? StatusFilter,
    PageRequest Page);

public sealed class GetOwnedLearningPathsQueryHandler
{
    private readonly ILearningPathRepository _repository;
    public GetOwnedLearningPathsQueryHandler(ILearningPathRepository repository) => _repository = repository;

    public async Task<PagedResult<LearningPathListItemDto>> HandleAsync(
        GetOwnedLearningPathsQuery query, CancellationToken cancellationToken)
    {
        var (items, total) = await _repository
            .GetPagedAsync(query.Owner, query.StatusFilter, query.Page, cancellationToken)
            .ConfigureAwait(false);

        var dtos = items.Select(LearningPathListItemDto.From).ToList();
        return PagedResult<LearningPathListItemDto>.From(dtos, total, query.Page);
    }
}
