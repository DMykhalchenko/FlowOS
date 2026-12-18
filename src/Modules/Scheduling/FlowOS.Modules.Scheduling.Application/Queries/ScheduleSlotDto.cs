// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

public sealed record ScheduleSlotDto(
    Guid Id,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Capacity,
    string Status,
    string EventType = "Class",
    // #4952 — nullable: a venue-less slot has neither. Guid.Empty (the old `default`) was already a
    // stand-in for "none"; a real null replaces it rather than adding a second "no value" convention.
    Guid? TenantId = null,
    Guid? HallId = null,
    string? Description = null,
    DateTimeOffset UpdatedAt = default,
    int Sequence = 0,
    // TRC-ICAL-FEED-001 (#5025) — what SlotDetail's feed toggle reads back. Defaults to true, the same
    // value ScheduleSlot's constructor and the column's DB default carry, so a DTO built positionally
    // without it still describes an included slot rather than silently claiming an excluded one.
    bool IncludeInPublicFeed = true,
    // #5698 — the instructor's name and platform actor, mirroring FeedSlotDto.InstructorActorId (#5565).
    // `From` (a single-slot, no-join mapping) leaves both at their default: neither is derivable from the
    // ScheduleSlot aggregate alone (InstructorId is a StudioInstructorId, and the roster join lives with
    // the caller, not the entity) — only a caller with the instructor repository in hand can populate them,
    // the same way GetHostFeedHandler does for FeedSlotDto.
    string InstructorDisplayName = "",
    Guid? InstructorActorId = null,
    // #6314 — the class's stated price, so the «Бронювання» detail sheet can show what the booking is for
    // without a second slot read. Null = no price set, 0 = free (ScheduleSlot.PriceKopecks' own meaning).
    long? PriceKopecks = null,
    bool ByInvitation = false,
    // DEC-354 / #7673 — the leader's own switch, only. Whether a class is confidential is ClassConfidentiality's answer; the route of a booking asks this part of it.
    bool Confidential = false,
    // #6978 — the FORMAT only. The meeting link is deliberately not a member of this shared DTO: every public
    // reader maps through it, and a link added here would reach all of them (DEC-163).
    string Format = "InPerson",
    // DEC-236 item 5 / #7385 — when an in-person class was moved online, else null. A moment, not the link: it tells a student whether they booked a
    // hall before it changed, and nothing else.
    DateTimeOffset? MovedOnlineAtUtc = null,
    // #7307 — see ScheduleSlot.OriginalStart.
    DateTimeOffset? OriginalStart = null,
    // #7309 — when a Paused class goes on; null otherwise (D13-R3 «Пауза · продовжимо о …»).
    DateTimeOffset? ResumeAtUtc = null,
    // DEC-229 item 3 (#7345) — the class as parts; a class given none carries the one part its discipline and leader describe, so a reader never has to branch.
    IReadOnlyList<SlotPartDto>? Parts = null,
    // #7362 (D16-A2) — when the alarm began, for a slot in Alarm; the space's banner says «Тривога · 12:20» from it.
    DateTimeOffset? AlarmSinceUtc = null,
    // D52-B1 (#10300) — «Скасувати, якщо мало записів»: null = the rule is off.
    int? MinBookingsCount = null,
    int? MinBookingsHoursBefore = null,
    // #13155 (D52-X104) — the «Нагадати» minimum; null = no reminder.
    int? RemindBelowCount = null,
    // DEC-236 item 4 / #7407 — «онлайн · не в залі»: a renter's class moved online, derived from the slot (ScheduleSlot.IsNotInHall), never stored.
    bool NotInHall = false,
    // #11777 — the class is the practitioner's own (a teacher's class, whether held in a hall or not): the studio's pickers ask it with `Confidential` and the route flag to know the actor route holds the class.
    bool OwnedByPractitioner = false)
{
    public static ScheduleSlotDto From(ScheduleSlot slot) => new(
        slot.Id.Value,
        slot.Title,
        slot.ScheduledRange.StartUtc,
        slot.ScheduledRange.EndUtc,
        slot.Capacity ?? 0,
        slot.Status.ToString(),
        slot.EventType.ToString(),
        slot.TenantId?.Value,
        slot.HallId?.Value,
        slot.Description,
        slot.UpdatedAt,
        slot.Sequence,
        slot.IncludeInPublicFeed,
        PriceKopecks: slot.PriceKopecks,
        ByInvitation: slot.ByInvitation,
        Confidential: slot.IsConfidential,
        Format: slot.Format.ToString(),
        MovedOnlineAtUtc: slot.MovedOnlineAtUtc,
        OriginalStart: slot.OriginalStart,
        ResumeAtUtc: slot.ResumeAtUtc,
        Parts: [.. slot.EffectiveParts.Select(p => new SlotPartDto(p.Order, p.Discipline, p.LeaderId?.Value, p.Minutes))],
        AlarmSinceUtc: slot.AlarmSinceUtc,
        MinBookingsCount: slot.MinBookingsCount,
        MinBookingsHoursBefore: slot.MinBookingsHoursBefore,
        RemindBelowCount: slot.RemindBelowCount,
        NotInHall: slot.IsNotInHall,
        OwnedByPractitioner: slot.Owner.Kind == SlotOwnerKind.Practitioner);
}

// One part of a class as the readers see it; the leader is the roster entry's id.
public sealed record SlotPartDto(int Order, string Discipline, Guid? LeaderId, int Minutes);
