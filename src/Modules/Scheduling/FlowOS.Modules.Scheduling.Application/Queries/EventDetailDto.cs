// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// The full view of a single event (slot). Booked count / payment state are stitched by the caller
// from the Booking module — this DTO is the scheduling-owned core.
public sealed record EventDetailDto(
    Guid SlotId,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    // #4952 — nullable: a venue-less event has none.
    Guid? TenantId,
    // DEC-094 rule 1 (#4544) — WHO owns the event, which is not the same question as the TenantId above
    // (where it happens). Required and positional rather than trailing-optional: a defaulted owner would
    // silently mean "the venue", which is precisely the routing this field exists to end.
    SlotOwner Owner,
    string InstructorDisplayName,
    Guid? InstructorActorId,
    int Capacity,
    string Status,
    // The hall (зал) this slot is held in, resolved from HallId (#2096); null = no specific hall.
    string? HallName,
    // The slot's price in kopecks (#2245): null = no price set, 0 = free class, >0 = paid.
    long? PriceKopecks = null,
    // The discipline taxonomy slug carried on the slot (#2150); the caller resolves its element hue.
    string? Discipline = null,
    // A longer class blurb (#2247); null = no description block in the event detail.
    string? Description = null,
    // The class cover image URL (#2095), from ScheduleSlot.CoverImageUrl; null = no image, the hero
    // renders its empty state.
    string? CoverImageUrl = null,
    // The hall's own photo (#3304), carried BESIDE CoverImageUrl and never folded into it. A class with
    // no cover of its own shows the room it happens in, but the two stay distinguishable: the edit form
    // reads "no cover chosen" from CoverImageUrl, and folding the fallback here would make it save the
    // hall's photo onto the slot the first time anyone edited it. null = the hall has no photo either.
    string? HallPhotoUrl = null,
    // #6613 — the typed address a venue-less slot was created with (ScheduleSlot.Location, #6538); null
    // for a hall-held slot, whose place is HallName, and for any slot created without one.
    string? Location = null,
    // #6767 — ScheduleEventType name; the detail sheet shows one participant (no fill dots, no waitlist)
    // for "Individual".
    string EventType = "Class",
    // #6978 / DEC-163 — "InPerson" | "Online". The FORMAT only: the meeting link is never on this shared DTO
    // (public pages read it too); it leaves only through the guarded OnlineJoinClient.
    string Format = "InPerson",
    // #7307 — the start the attendees were first told, when the class has been moved (D13-R5); null otherwise.
    DateTimeOffset? OriginalStart = null,
    // #7309 — when a Paused class goes on; null otherwise (D13-R3 «Пауза · продовжимо о …»).
    DateTimeOffset? ResumeAtUtc = null,
    // DEC-384 / #7345 — the practices of the class's parts, part 0's first; null for a class of one practice. What an occurrence opened by hand remembers (Attendance).
    IReadOnlyList<string>? PartDisciplines = null,
    // #7347 — when an alarm that is going on began; null otherwise. What an occurrence opened during it is held from.
    DateTimeOffset? AlarmSinceUtc = null,
    // #7476 — what to bring; null = nothing. Shown in the booked-class sheet.
    string? WhatToBring = null,
    // #7377 — the platform the class's room link is on (MeetingProvider name: Zoom, GoogleMeet, Teams, YouTube, Other), read off the link's host and null
    // without a link. A NAME only: the link itself never leaves the guarded OnlineJoinClient (DEC-163 item 4).
    string? MeetingProvider = null,
    // #7673 — the leader's confidentiality switch; the route of a booking asks it (ActorSlotBooker.IsActorRouteInHall).
    bool Confidential = false,
    // #13513 — the class's «cancel if too few book» rule; null = none. The class page tells a booked student when the check is.
    FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? MinBookings = null);
