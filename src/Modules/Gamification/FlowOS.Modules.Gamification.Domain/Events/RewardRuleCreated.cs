// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Domain.Events;

public sealed record RewardRuleCreated(
    TenantId? TenantId,
    RewardRuleId RuleId,
    RewardOwner Owner,
    RewardTrigger Trigger,
    RewardKind Kind,
    DateTimeOffset OccurredAt)
    : ICarriesPersonalData
{
    // A teacher's own rules are that person's data (DEC-137): reported for a Practitioner owner. A studio's rules belong to the
    // studio and name nobody.
    public void Describe(IPersonalDataWriter writer) => RewardRuleExport.Describe(writer, Owner, RuleId, Trigger, Kind, "created_at", OccurredAt);
}
