// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Gamification.Application.Queries;

public sealed record GetTenantRewardsQuery(TenantId TenantId);

public sealed class GetTenantRewardsQueryHandler
{
    private readonly IRewardRepository _repository;
    public GetTenantRewardsQueryHandler(IRewardRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<RewardDto>> HandleAsync(GetTenantRewardsQuery query, CancellationToken cancellationToken)
    {
        var rewards = await _repository.GetActiveAsync(query.TenantId, cancellationToken).ConfigureAwait(false);
        return rewards.Select(RewardDto.From).ToList();
    }
}
