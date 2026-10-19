// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Domain.Events;

// The one description the three rule events share, so they cannot drift apart.
internal static class RewardRuleExport
{
    public static void Describe(
        IPersonalDataWriter writer, RewardOwner owner, RewardRuleId ruleId, RewardTrigger trigger, RewardKind kind,
        string whenField, DateTimeOffset when)
    {
        if (owner.Kind != RewardOwnerKind.Practitioner)
            return;

        writer.About(PersonalDataSubject.Actor(new PlatformActorId(owner.Id)), "gamification.reward_rule")
              .Field("rule_id", ruleId.Value.ToString())
              .Field("trigger", trigger.ToString())
              .Field("kind", kind.ToString())
              .Field(whenField, when);
    }
}
