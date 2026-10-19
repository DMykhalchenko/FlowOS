// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Domain.Events;

public sealed record RewardRuleDeactivated(
    TenantId? TenantId,
    RewardRuleId RuleId,
    RewardOwner Owner,
    RewardTrigger Trigger,
    RewardKind Kind,
    DateTimeOffset OccurredAt)
    : ICarriesPersonalData
{
    public void Describe(IPersonalDataWriter writer) => RewardRuleExport.Describe(writer, Owner, RuleId, Trigger, Kind, "deactivated_at", OccurredAt);
}
