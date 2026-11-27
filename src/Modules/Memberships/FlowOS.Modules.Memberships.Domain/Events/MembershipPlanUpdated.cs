// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Events;

/// <summary>
/// A plan's sellable terms changed. Carries the NEW terms in full rather than a delta, so a projection
/// (#3740's public list) can be rebuilt from this event alone — without it, anything projected from
/// <see cref="MembershipPlanCreated"/> would keep the launch price forever with no event able to correct it.
/// </summary>
public sealed record MembershipPlanUpdated(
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
