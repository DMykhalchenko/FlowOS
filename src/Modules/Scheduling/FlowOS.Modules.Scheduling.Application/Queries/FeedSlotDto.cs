// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Application.Queries;

// Shared feed-slot projection for role feeds (teacher own-schedule, host studio-schedule).
// Student feed keeps its own DTO (StudentFeedSlotDto) for source-compatibility.
public sealed record FeedSlotDto(
    Guid Id,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    // #4952 — nullable: a venue-less slot has none.
    Guid? TenantId,
    string InstructorDisplayName,
    int CapacityTotal,
    // #2530 — where the class happens. Every feed row has a location slot and FlowCard draws a pin for
    // it; nothing has ever filled it, so every class in every feed happened NOWHERE. The projection
    // carries the hall so the Web layer can name the place.
    Guid? HallId = null,
    // #5565 — the instructor's platform actor, so the Web layer can resolve their face. The projection
    // carried the display NAME only, so every row this DTO feeds drew the monogram fallback while the
    // same teacher rendered their photo one feed-cell away in «Обране», which resolves faces itself.
    // Null when the slot has no instructor or the instructor record is not linked to an actor.
    Guid? InstructorActorId = null);
