// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Events;

// DEC-459: a drawn visit went back, because the mark it was drawn for was taken off after the close.
public sealed record VisitReturned(
    TenantId TenantId,
    MembershipId MembershipId,
    Guid AttendanceId,
    int RemainingVisitsAfter,
    DateTimeOffset OccurredAt);
