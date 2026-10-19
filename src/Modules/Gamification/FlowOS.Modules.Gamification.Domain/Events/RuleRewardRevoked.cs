// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Domain.Events;

// A rule's badge taken back because the plan that earned it was withdrawn from (#7397, DEC-154 item 5).
public sealed record RuleRewardRevoked(
    TenantId? TenantId,
    RewardGrantId GrantId,
    GamificationSubject Subject,
    RewardRuleId RuleId,
    DateTimeOffset OccurredAt)
    : ICarriesPersonalData
{
    public void Describe(IPersonalDataWriter writer)
    {
        if (Subject.Kind != GamificationSubjectKind.PlatformActor)
            return;
        writer.About(PersonalDataSubject.Actor(new PlatformActorId(Subject.Id)), "gamification.rule_badge")
              .Field("grant_id", GrantId.Value.ToString())
              .Field("rule_id", RuleId.Value.ToString())
              .Field("revoked_at", OccurredAt);
    }
}
