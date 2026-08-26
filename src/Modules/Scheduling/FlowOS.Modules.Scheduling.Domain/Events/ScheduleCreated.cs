// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

// TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4409) — Start/End/Location added for the calendar-sync outbox
// consumer (#4397 tree) to build a provider event without a follow-up query. Location is resolved to a
// display string (the Hall's name) at CREATE time, by the Application-layer command handler that already
// loads the Hall for the hallCapacity invariant — NOT a cross-module resolution: Hall is Scheduling's own
// aggregate (src/Modules/Scheduling/.../Domain/Entities/Hall.cs), so this event never reaches outside its
// own module's boundary. See docs/domain/events.md for the mechanism this task chose and why the
// HallId-only alternative was rejected.
public sealed record ScheduleCreated(
    TenantId TenantId,
    ScheduleSlotId SlotId,
    DateTimeOffset OccurredAtUtc,
    int Capacity,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string Location,
    // DEC-094 rule 1 (#4543) — the party that owns the event, carried so a consumer never has to infer
    // the earner from TenantId. Under hoteling the venue and the owner are different parties.
    SlotOwner Owner);
