// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Domain.Events;

// A badge given because an owner's rule fired (#7397). Deliberately not RewardGranted: that event's contract is a priced reward and
// the points it cost, and the data export reads it by that shape.
public sealed record RuleRewardGranted(
    TenantId? TenantId,
    RewardGrantId GrantId,
    GamificationSubject Subject,
    RewardRuleId RuleId,
    string BadgeName,
    DateTimeOffset OccurredAt)
    : ICarriesPersonalData
{
    // See AchievementUnlocked.Describe: only a platform actor's own badges are reported here.
    public void Describe(IPersonalDataWriter writer)
    {
        if (Subject.Kind != GamificationSubjectKind.PlatformActor)
            return;
        writer.About(PersonalDataSubject.Actor(new PlatformActorId(Subject.Id)), "gamification.rule_badge")
              .Field("grant_id", GrantId.Value.ToString())
              .Field("rule_id", RuleId.Value.ToString())
              .Field("badge", BadgeName)
              .Field("granted_at", OccurredAt);
    }
}
