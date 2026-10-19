// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Commands;

// A studio defines its reward. A teacher's reward (RewardOwner.Practitioner) arrives with the owner's rules
// (DEC-248 items 1–5, #7397); this command stays the studio's.
public sealed record DefineRewardCommand(TenantId TenantId, string Name, int PointCost);

public sealed class DefineRewardHandler
{
    private readonly IRewardRepository _repository;

    public DefineRewardHandler(IRewardRepository repository) => _repository = repository;

    public async Task<RewardDto> HandleAsync(DefineRewardCommand command, CancellationToken cancellationToken)
    {
        var reward = Reward.Create(RewardOwner.Studio(command.TenantId), command.Name, command.PointCost);
        await _repository.AddAsync(reward, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return RewardDto.From(reward);
    }
}
