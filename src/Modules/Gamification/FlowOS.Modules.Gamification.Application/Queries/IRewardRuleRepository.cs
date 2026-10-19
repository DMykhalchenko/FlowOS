// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Queries;

public interface IRewardRuleRepository
{
    // A rule of another owner is «not found», never «forbidden»: the owner is matched by Kind AND Id (a tenant's Guid may equal an
    // actor's, ADR-0019), and the answer does not say whether the rule exists for someone else.
    Task<RewardRule?> FindAsync(RewardOwner owner, RewardRuleId ruleId, CancellationToken cancellationToken);

    // The owner's own rules, newest first.
    Task<IReadOnlyList<RewardRule>> GetByOwnerAsync(RewardOwner owner, bool includeInactive, CancellationToken cancellationToken);

    // EVERY rule the owner ever made for the trigger, active or not — the source needs to know whether there ever was one.
    Task<IReadOnlyList<RewardRule>> GetForTriggerAsync(RewardOwner owner, RewardTrigger trigger, CancellationToken cancellationToken);

    // How many of the owner's rules are active — what the cap counts (a deactivated rule does not).
    Task<int> CountActiveAsync(RewardOwner owner, CancellationToken cancellationToken);

    // Every rule this teacher owns (OwnerKind = Practitioner AND OwnerId), for the account merge (DEC-137 §4).
    Task<IReadOnlyList<RewardRule>> GetOwnedByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    Task AddAsync(RewardRule rule, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
