// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Events;

public sealed record TeacherMembershipSold(
    PlatformActorId TeacherId,
    MembershipId MembershipId,
    PlatformActorId StudentId,
    string PlanName,
    int Visits,
    bool IsUnlimited,
    DateTimeOffset ValidFrom,
    DateTimeOffset ValidUntil,
    DateTimeOffset OccurredAt);
