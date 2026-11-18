// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Events;

public sealed record TeacherMembershipVisitRedeemed(
    PlatformActorId TeacherId,
    MembershipId MembershipId,
    Guid AttendanceId,
    int RemainingVisitsAfter,
    DateTimeOffset OccurredAt);
