// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

// TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4438) — raised by UpdateTimeRange and UpdateDetails so the
// calendar-sync outbox consumer can re-push an edited (rescheduled or relocated) session to Google. Same
// field set as ScheduleCreated (#4409), minus Capacity, which the update path's callers do not need for a
// calendar payload — Google's events.update is a full-resource PUT (see IGoogleCalendarAdapter), so the
// consumer always needs a complete current snapshot, not a diff of what changed.
public sealed record ScheduleUpdated(
    TenantId TenantId,
    ScheduleSlotId SlotId,
    DateTimeOffset OccurredAtUtc,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string Location);
