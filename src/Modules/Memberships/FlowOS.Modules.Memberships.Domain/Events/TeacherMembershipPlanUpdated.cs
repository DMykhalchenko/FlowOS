// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Events;

// #12666 — a teacher changed the terms of their own plan; what students already hold is not touched.
public sealed record TeacherMembershipPlanUpdated(
    PlatformActorId TeacherId,
    MembershipPlanId PlanId,
    string Name,
    int VisitCount,
    bool IsUnlimited,
    int ValidityDays,
    long PriceKopecks,
    PlanScope Scope,
    DateTimeOffset OccurredAt,
    int? GiftValidMonths = null);
