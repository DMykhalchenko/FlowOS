// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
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
    // #4952 — nullable: a venue-less (tenantless) ScheduleSlot can now be created.
    TenantId? TenantId,
    ScheduleSlotId SlotId,
    DateTimeOffset OccurredAtUtc,
    int Capacity,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string Location,
    // #4647 — the hall as Scheduling's own id, not the display name Location already carries. The rent
    // raiser has to find the grant that authorised this creation, and a grant may be scoped to ONE hall;
    // a name cannot answer that. Additive for the same reason and in the same shape as Location (#4409):
    // the consumer would otherwise need a follow-up query into another module's write model.
    Guid? HallId,
    // DEC-094 rule 1 (#4543) — the party that owns the event, carried so a consumer never has to infer
    // the earner from TenantId. Under hoteling the venue and the owner are different parties.
    SlotOwner Owner,
    // #6978 — the format only, NEVER the link (see SlotMeetingLinkChanged). Trailing with a default so outbox
    // JSON written before this field existed still deserialises as InPerson.
    ClassFormat Format = ClassFormat.InPerson,
    // DEC-229 item 3 (#7345) — the class as parts (a class with none given carries the one part its discipline and leader describe). Trailing with a default so outbox JSON
    // written before this field existed still deserialises, as null.
    IReadOnlyList<SlotPart>? Parts = null);
