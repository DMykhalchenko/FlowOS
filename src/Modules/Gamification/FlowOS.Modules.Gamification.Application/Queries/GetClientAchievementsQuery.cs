// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Queries;

public sealed record GetClientAchievementsQuery(TenantId? TenantId, GamificationSubject Subject, PageRequest Page);

public sealed class GetClientAchievementsQueryHandler
{
    private readonly IAchievementRepository _repository;

    public GetClientAchievementsQueryHandler(IAchievementRepository repository) => _repository = repository;

    public async Task<PagedResult<AchievementDto>> HandleAsync(GetClientAchievementsQuery query, CancellationToken cancellationToken)
    {
        var total = await _repository.CountBySubjectAsync(query.TenantId, query.Subject, cancellationToken).ConfigureAwait(false);
        var achievements = await _repository.GetBySubjectAsync(query.TenantId, query.Subject, query.Page.Skip, query.Page.PageSize, cancellationToken).ConfigureAwait(false);
        return PagedResult<AchievementDto>.From(achievements.Select(AchievementDto.From).ToList(), total, query.Page);
    }
}
