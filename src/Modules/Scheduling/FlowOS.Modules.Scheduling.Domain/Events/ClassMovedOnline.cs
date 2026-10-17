// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

// #7902 / DEC-236 — an in-person class became an online one (MoveOnline, as part of cancelling the hall rental it sat in). It exists because
// nothing that reaches PEOPLE consumed ScheduleUpdated: the people booked into the class found out from an empty hall. The link is in NO event
// (INV-SCH-012) — a consumer tells the booked that the class is online and that the link appears in the join window, never what it is.
// Raised once per move; a repeat with the same link is a no-op and raises nothing; a draft nobody is booked into raises nothing.
public sealed record ClassMovedOnline(
    // Nullable like every other class event (#4952), though a class that was in a hall has a venue and so a tenant.
    TenantId? TenantId,
    ScheduleSlotId SlotId,
    DateTimeOffset MovedOnlineAtUtc);
