// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Domain.Events;

// A free class given because a studio's rule fired (#7400, DEC-248 item 6). Its fulfilment — a membership of Visits visits — is Memberships'
// and is composed in Web from this event. Always a studio's client: a teacher without a studio gives no free class (RewardRule), so the tenant is
// never null. Not RewardGranted, for the reason RuleRewardGranted is not: that event is a priced reward and the data export reads it by that shape.
public sealed record RuleFreeClassGranted(
    TenantId TenantId,
    RewardGrantId GrantId,
    GamificationSubject Subject,
    RewardRuleId RuleId,
    int Visits,
    DateTimeOffset OccurredAt);
