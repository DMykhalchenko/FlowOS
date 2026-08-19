// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;

namespace FlowOS.Modules.LearningPaths.Application.Queries;

public sealed record GetTenantLearningPathsQuery(
    TenantId TenantId,
    LearningPathStatus? StatusFilter,
    PageRequest Page);

public sealed class GetTenantLearningPathsQueryHandler
{
    private readonly ILearningPathRepository _repository;
    public GetTenantLearningPathsQueryHandler(ILearningPathRepository repository) => _repository = repository;

    public async Task<PagedResult<LearningPathListItemDto>> HandleAsync(
        GetTenantLearningPathsQuery query, CancellationToken cancellationToken)
    {
        var (items, total) = await _repository
            .GetPagedAsync(query.TenantId, query.StatusFilter, query.Page, cancellationToken)
            .ConfigureAwait(false);

        var dtos = items.Select(LearningPathListItemDto.From).ToList();
        return PagedResult<LearningPathListItemDto>.From(dtos, total, query.Page);
    }
}
