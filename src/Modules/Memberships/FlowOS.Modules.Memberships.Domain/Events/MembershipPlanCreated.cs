// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Events;

public sealed record MembershipPlanCreated(
    TenantId TenantId,
    MembershipPlanId PlanId,
    string Name,
    int VisitCount,
    bool IsUnlimited,
    int ValidityDays,
    long PriceKopecks,
    DateTimeOffset OccurredAt,
    bool CoversIndividualSessions = false,
    // #7409 — appended, never reordered (the outbox writes the payload); the bool above is its Individual bit.
    PlanScope Scope = PlanScope.Group,
    // DEC-418 (#10847) — appended: the plan's pause allowance in days (null = no rule, 0 = no pause).
    int? PauseDaysAllowed = null,
    // DEC-419 (#10848) — appended: the plan's first-visit start, in days after purchase (null = the term starts at purchase).
    int? FirstVisitStartWithinDays = null,
    // D52-X39 (#11551) — appended: how many months a gift of this plan can be activated (null = not sold as a gift).
    int? GiftValidMonths = null);
