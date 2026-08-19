// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Application.Queries;

// The full view of a single event (slot). Booked count / payment state are stitched by the caller
// from the Booking module — this DTO is the scheduling-owned core.
public sealed record EventDetailDto(
    Guid SlotId,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    Guid TenantId,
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
    string? HallPhotoUrl = null);
