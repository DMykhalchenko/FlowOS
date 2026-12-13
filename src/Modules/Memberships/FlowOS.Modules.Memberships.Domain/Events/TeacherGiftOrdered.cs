// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Events;

// #12603 (D52-X88) — a person ordered a teacher's plan as a gift; the money is not in yet, so no code exists.
public sealed record TeacherGiftOrdered(
    PlatformActorId TeacherId, PlatformActorId Buyer, TeacherGiftOrderId OrderId, MembershipPlanId PlanId, long PriceKopecks, DateTimeOffset OccurredAt);
