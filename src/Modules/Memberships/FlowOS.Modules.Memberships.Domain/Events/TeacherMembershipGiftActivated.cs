// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Events;

/// <summary>The recipient activated a teacher's gift: a teacher's membership in their name exists.</summary>
public sealed record TeacherMembershipGiftActivated(
    PlatformActorId TeacherId,
    TeacherMembershipGiftId GiftId,
    PlatformActorId Recipient,
    MembershipId MembershipId,
    DateTimeOffset OccurredAt);
