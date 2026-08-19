// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Events;

public sealed record VisitConsumed(
    TenantId TenantId,
    MembershipId MembershipId,
    Guid AttendanceId,
    Guid BookingId,
    int RemainingVisitsAfter,
    DateTimeOffset OccurredAt);
