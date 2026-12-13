// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Events;

// #12603 (DEC-426 item 3) — like the space's gift events, none of these carries the code or the recipient's name: the code opens the gift and an event is read by handlers and logs.
public sealed record TeacherMembershipGiftIssued(
    PlatformActorId TeacherId,
    TeacherMembershipGiftId GiftId,
    MembershipPlanId PlanId,
    PlatformActorId Buyer,
    DateTimeOffset ValidUntil,
    DateTimeOffset OccurredAt);
