// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Domain.Events;

// A discount given because a studio's rule fired (#8074, DEC-455). Its fulfilment — a coupon of Percent off one single class — is Payments' and is
// composed in Web from this event. Always a studio's client, so the tenant is never null (DEC-248 item 6).
public sealed record RuleDiscountGranted(
    TenantId TenantId,
    RewardGrantId GrantId,
    GamificationSubject Subject,
    RewardRuleId RuleId,
    int Percent,
    DateTimeOffset OccurredAt);
