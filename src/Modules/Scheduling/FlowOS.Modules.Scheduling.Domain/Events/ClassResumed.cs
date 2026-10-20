// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

// #7309 — a paused class went on, by the host's hand. Not raised by the resume time passing: the time is a promise shown to people, not a timer.
public sealed record ClassResumed(
    TenantId? TenantId,
    ScheduleSlotId SlotId,
    DateTimeOffset ResumedAtUtc);
