// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Events;

public sealed record TeacherMembershipPlanCreated(
    PlatformActorId TeacherId,
    MembershipPlanId PlanId,
    string Name,
    int VisitCount,
    bool IsUnlimited,
    int ValidityDays,
    long PriceKopecks,
    PlanScope Scope,
    DateTimeOffset OccurredAt,
    // D52-X39 (#11551) — appended: how many months a gift of this plan can be activated (null = not sold as a gift).
    int? GiftValidMonths = null);
