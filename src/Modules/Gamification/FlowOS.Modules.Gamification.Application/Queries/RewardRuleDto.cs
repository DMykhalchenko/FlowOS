// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Queries;

public sealed record RewardRuleDto(
    Guid Id, RewardTrigger Trigger, int Threshold, RewardKind Kind, int Value, BadgeSpec? Badge, bool IsActive, DateTimeOffset CreatedAt)
{
    public static RewardRuleDto From(RewardRule r) =>
        new(r.Id.Value, r.Trigger, r.Threshold, r.Kind, r.Value, r.Badge, r.IsActive, r.CreatedAt);
}
