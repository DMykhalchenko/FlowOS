// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Gamification.Application.Commands;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Gamification;

public interface IRewardRulesClient
{
    // The owner's own rules, active and deactivated: the owner is part of the question (#7397), never a filter applied after.
    Task<IReadOnlyList<RewardRuleDto>> GetRulesAsync(RewardOwner owner, CancellationToken cancellationToken);

    // «Видано за …»: what the owner's rules gave in [from, to).
    Task<int> CountIssuedAsync(RewardOwner owner, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    Task CreateAsync(RewardOwner owner, RewardTrigger trigger, int threshold, RewardKind kind, int value, BadgeSpec? badge, CancellationToken cancellationToken);

    // What a rule counts and gives (its trigger and kind) never changes: a different one is a new rule (DEC-369).
    Task UpdateAsync(RewardOwner owner, Guid ruleId, int threshold, int value, BadgeSpec? badge, CancellationToken cancellationToken);

    Task DeactivateAsync(RewardOwner owner, Guid ruleId, CancellationToken cancellationToken);
}
