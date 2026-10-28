// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

// TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4438) — raised by UpdateTimeRange and UpdateDetails so the
// calendar-sync outbox consumer can re-push an edited (rescheduled or relocated) session to Google. Same
// field set as ScheduleCreated (#4409), minus Capacity, which the update path's callers do not need for a
// calendar payload — Google's events.update is a full-resource PUT (see IGoogleCalendarAdapter), so the
// consumer always needs a complete current snapshot, not a diff of what changed.
public sealed record ScheduleUpdated(
    // #4952 — nullable: a venue-less (tenantless) ScheduleSlot can also be updated.
    TenantId? TenantId,
    ScheduleSlotId SlotId,
    DateTimeOffset OccurredAtUtc,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string Location,
    // DEC-094 rule 1 (#4543) — same reason as ScheduleCreated: an edited slot's snapshot must still say
    // who owns it. Ownership itself is not editable in this slice; the field is carried, not changed.
    SlotOwner Owner,
    // #6978 — the format only, NEVER the link (see SlotMeetingLinkChanged). Trailing with a default so outbox
    // JSON written before this field existed still deserialises as InPerson.
    ClassFormat Format = ClassFormat.InPerson,
    // #7307 — the start the attendees were first told, null until the slot's time first changes while it is open.
    // Trailing with a default so outbox JSON written before this field existed still deserialises.
    DateTimeOffset? OriginalStart = null,
    // DEC-229 item 3 (#7345) — same as ScheduleCreated: the class as parts, null in outbox JSON written before the field existed.
    IReadOnlyList<SlotPart>? Parts = null);
