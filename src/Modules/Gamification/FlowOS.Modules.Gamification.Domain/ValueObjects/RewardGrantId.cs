// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Gamification.Domain.ValueObjects;

public readonly record struct RewardGrantId(Guid Value)
{
    public static RewardGrantId New() => new(Guid.NewGuid());
}
