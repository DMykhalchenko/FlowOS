// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Events;

/// <summary>A teacher's gift passed its date unactivated.</summary>
public sealed record TeacherMembershipGiftExpired(PlatformActorId TeacherId, TeacherMembershipGiftId GiftId, DateTimeOffset OccurredAt);
