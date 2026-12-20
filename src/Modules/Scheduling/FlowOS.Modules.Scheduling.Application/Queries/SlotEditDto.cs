// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// The editable projection of a single slot (#2173): the exact field set the create form carries, used
// to pre-fill the edit page. Tenant-scoped — resolved via GetSlotForEditQuery.
public sealed record SlotEditDto(
    Guid Id,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Capacity,
    Guid? HallId,
    string? Discipline,
    long? PriceKopecks,
    string Status,
    string? Description = null,
    // The class cover image URL (#2095), so the edit form can show the current image as its preview.
    string? CoverImageUrl = null,
    // The assigned instructor (#3261), so the edit form can prefill its required teacher select. Null
    // for a slot created before the field existed — the form then simply starts unselected.
    Guid? InstructorId = null,
    // #3330 — the stored event type, so the edit form's type control can show it instead of displaying
    // nothing a saved slot can read back (the #3304 create-only limitation this task removes).
    string EventType = "Class",
    // #6538 — the address a venue-less slot was created with, shown read-only on its edit page; null when none was stored.
    string? Location = null,
    // #6608 — the pin a venue-less slot was created with, so a clone can carry the address AND its coordinate.
    GeoCoordinates? GeoLocation = null,
    // #7317 — the class's format, so the wizard's edit view can show it (it is fixed at creation, INV-SCH-011). The meeting link is NOT
    // here on purpose: DEC-163 keeps it out of every shared DTO, and a record's ToString would print it.
    ClassFormat Format = ClassFormat.InPerson,
    // #7317 E3 — the class belongs to a series (a RecurrenceGroupId), and how many LATER classes of it an edit «for this and the following» would reach. The count is
    // read by GetSlotForEditHandler (a DTO built from one slot cannot know it); From() leaves it 0, which reads as «nothing follows».
    bool InSeries = false,
    int FollowingCount = 0,
    // #8251 (EditOverviewFeed) — whether the class is shown in the space's feed and on its page, so «Змінити» can show the switch it is set by.
    bool IncludeInPublicFeed = true,
    // #7476 — the edit form carries it forward.
    string? WhatToBring = null,
    // D52-B1 (#10300) — «Скасувати, якщо мало записів» as the edit form reads it back; both null = the rule is off.
    int? MinBookingsCount = null,
    int? MinBookingsHoursBefore = null,
    // #13155 (D52-X104) — the «Нагадати» minimum; null = no reminder.
    int? RemindBelowCount = null,
    // #7673 — the leader's confidentiality switch, for the edit form's row (the wizard's step 4).
    bool Confidential = false,
    // #11698 — the hall a practitioner's own class rents, and its studio: the one it is held in, or the one a draft plans (#11695). Both null for every other class.
    Guid? RentedStudioId = null,
    Guid? RentedHallId = null,
    IReadOnlyList<string>? Audiences = null,
    // #7669 — the stored parts of a class of parts, so the wizard can edit them; null for a class given none.
    IReadOnlyList<SlotPartDto>? Parts = null)
{
    public static SlotEditDto From(ScheduleSlot slot) => new(
        slot.Id.Value,
        slot.Title,
        slot.ScheduledRange.StartUtc,
        slot.ScheduledRange.EndUtc,
        slot.Capacity ?? 0,
        slot.HallId?.Value,
        slot.Discipline,
        slot.PriceKopecks,
        slot.Status.ToString(),
        slot.Description,
        slot.CoverImageUrl,
        slot.InstructorId?.Value,
        slot.EventType.ToString(),
        slot.Location,
        slot.GeoLocation,
        slot.Format,
        slot.RecurrenceGroupId is not null,
        IncludeInPublicFeed: slot.IncludeInPublicFeed,
        WhatToBring: slot.WhatToBring,
        MinBookingsCount: slot.MinBookingsCount,
        MinBookingsHoursBefore: slot.MinBookingsHoursBefore,
        RemindBelowCount: slot.RemindBelowCount,
        Confidential: slot.Confidential,
        Audiences: slot.Audiences,
        RentedStudioId: Rented(slot)?.Studio.Value,
        RentedHallId: Rented(slot)?.Hall.Value,
        Parts: slot.Parts.Count == 0 ? null : [.. slot.Parts.Select(p => new SlotPartDto(p.Order, p.Discipline, p.LeaderId?.Value, p.Minutes))]);

    private static PlannedLeasedHall? Rented(ScheduleSlot slot)
        => slot.Owner.Kind != SlotOwnerKind.Practitioner ? null
            : slot.TenantId is { } studio && slot.HallId is { } hall ? new PlannedLeasedHall(studio, hall)
            : slot.PlannedLeasedHall;
}
