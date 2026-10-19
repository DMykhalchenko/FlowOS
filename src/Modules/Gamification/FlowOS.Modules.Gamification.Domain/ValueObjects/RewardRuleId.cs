// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Gamification.Domain.ValueObjects;

public readonly record struct RewardRuleId(Guid Value)
{
    public static RewardRuleId New() => new(Guid.NewGuid());
}
