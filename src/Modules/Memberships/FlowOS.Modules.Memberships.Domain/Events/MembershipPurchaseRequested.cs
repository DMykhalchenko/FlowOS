// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Events;

/// <summary>
/// A client asked to buy a plan. Carries the SNAPSHOT of the terms, not the plan id alone, so a consumer
/// (#3736's order handler) charges what was offered at request time even if the plan is re-priced or
/// withdrawn before the payment lands.
/// </summary>
public sealed record MembershipPurchaseRequested(
    TenantId TenantId,
    MembershipPurchaseId PurchaseId,
    MembershipClientId ClientId,
    MembershipPlanId PlanId,
    string PlanName,
    int VisitCount,
    bool IsUnlimited,
    int ValidityDays,
    long PriceKopecks,
    DateTimeOffset OccurredAt,
    bool CoversIndividualSessions = false,
    // #7409 — appended, never reordered (the outbox writes the payload); the bool above is its Individual bit.
    PlanScope Scope = PlanScope.Group);
