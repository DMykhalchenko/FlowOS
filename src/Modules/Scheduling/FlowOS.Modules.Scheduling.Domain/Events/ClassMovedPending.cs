// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

// #7347 / DEC-385 item 6 — an alarm outlasted the space's threshold and the class was moved: its bookings and payment are kept and the new time is the host's to
// choose. The people booked into it are the audience, and the host's feed shows «Обрати новий час». Nullable tenant like every class event (#4952).
public sealed record ClassMovedPending(
    TenantId? TenantId,
    ScheduleSlotId SlotId,
    DateTimeOffset MovedAtUtc,
    DateTimeOffset WasStartUtc);
