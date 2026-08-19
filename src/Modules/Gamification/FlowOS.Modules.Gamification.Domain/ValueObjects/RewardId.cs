// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Gamification.Domain.ValueObjects;

public readonly record struct RewardId(Guid Value)
{
    public static RewardId New() => new(Guid.NewGuid());
}
