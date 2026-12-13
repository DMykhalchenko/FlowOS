// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Events;

/// <summary>An unactivated teacher's gift was returned to its buyer.</summary>
public sealed record TeacherMembershipGiftRefunded(PlatformActorId TeacherId, TeacherMembershipGiftId GiftId, PlatformActorId Buyer, DateTimeOffset OccurredAt);
