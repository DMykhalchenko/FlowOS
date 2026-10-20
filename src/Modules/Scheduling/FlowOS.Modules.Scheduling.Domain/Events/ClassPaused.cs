// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

// #7309 / DEC-182 item 3, DEC-192 F2 — the host paused a class by hand; it carries when it will go on, and no reason (none is asked).
// The people booked into it are the audience. Nullable tenant like every class event (#4952).
public sealed record ClassPaused(
    TenantId? TenantId,
    ScheduleSlotId SlotId,
    DateTimeOffset PausedAtUtc,
    DateTimeOffset ResumeAtUtc);
