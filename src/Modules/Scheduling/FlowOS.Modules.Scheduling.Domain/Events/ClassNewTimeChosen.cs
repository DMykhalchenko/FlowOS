// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

// #7347 / DEC-385 — the host chose the new time of a class that was moved after an alarm: it is open for booking again at that time. The people booked into it are
// the audience (they are told the new time), and the host's «Обрати новий час» item closes. Nullable tenant like every class event (#4952).
public sealed record ClassNewTimeChosen(
    TenantId? TenantId,
    ScheduleSlotId SlotId,
    DateTimeOffset ChosenAtUtc,
    DateTimeOffset WasStartUtc,
    DateTimeOffset NewStartUtc,
    DateTimeOffset NewEndUtc);
