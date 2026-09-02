// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

public sealed record BookingOpened(
    // #4952 — nullable: a venue-less (tenantless) ScheduleSlot can also open for booking.
    TenantId? TenantId,
    ScheduleSlotId SlotId,
    DateTimeOffset OpenedAtUtc,
    int Capacity);
