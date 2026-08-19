// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.Aggregates;

namespace FlowOS.Modules.Gamification.Application.Commands;

public sealed record DefineRewardCommand(TenantId TenantId, string Name, int PointCost);

public sealed class DefineRewardHandler
{
    private readonly IRewardRepository _repository;
    public DefineRewardHandler(IRewardRepository repository) => _repository = repository;

    public async Task<RewardDto> HandleAsync(DefineRewardCommand command, CancellationToken cancellationToken)
    {
        var reward = Reward.Create(command.TenantId, command.Name, command.PointCost);
        await _repository.AddAsync(reward, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return RewardDto.From(reward);
    }
}
