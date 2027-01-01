// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Events;

public sealed record VisitReturned(
    TenantId TenantId,
    MembershipId MembershipId,
    Guid AttendanceId,
    int RemainingVisitsAfter,
    DateTimeOffset OccurredAt);
