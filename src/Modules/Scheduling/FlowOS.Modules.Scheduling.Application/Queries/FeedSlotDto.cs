// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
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
    Guid? InstructorActorId = null,
    // #6139 — the CLASS's own discipline taxonomy slug (ScheduleSlot.Discipline), so the Web layer can
    // colour the row's accent from the event being shown rather than from whoever teaches it. The two
    // are different subjects (component-canon §6/§7) and were being conflated: this DTO never carried
    // the slot's own discipline, so every row fed by it fell to FlowCard's stable-hash colour fallback
    // instead of a real one. Null when the slot has no discipline set.
    string? Discipline = null,
    // #6767 — the slot's ScheduleEventType name, so a feed row can mark an individual session. A string
    // (as ScheduleSlotDto.EventType is) so no consumer needs Scheduling.Domain for the comparison.
    string EventType = "Class",
    // #6978 — ClassFormat name (a string, like EventType, so no consumer needs Scheduling.Domain). An online
    // class has no place: a feed row must not fall back to the studio's city for it.
    string Format = "InPerson",
    // #7307 — the start the attendees were first told, when the class has been moved (D13-R5); null otherwise.
    DateTimeOffset? OriginalStart = null,
    // #7309 — when a Paused class goes on; null otherwise (D13-R3 «Пауза · продовжимо о …»).
    DateTimeOffset? ResumeAtUtc = null,
    // #8134 — the slot's ScheduleSlotStatus name (a string, like Format), so a feed row can say «скасовано» / «чернетка» (the one-line class row, D13-R3). Null = a producer
    // that does not say, which reads as neither cancelled nor draft — never as «booking open», a claim nobody made.
    string? Status = null,
    // #7362 (D16-A2) — when the alarm began, for a slot in Alarm; null otherwise. The space's alarm banner says «Тривога · 12:20» from it.
    DateTimeOffset? AlarmSinceUtc = null,
    // DEC-255 D21-S6 (#7432) — the class's leader is not the one it was made with: the row says «Ім'я · заміна» (board SubstStudent / ActualSubst).
    bool LeaderReplaced = false,
    // DEC-255 D21-S1 (#7432, board ActualSubst) — the class still has no replacement for a leader who cannot come: a request is awaited, or the last one was declined or lapsed. Only the host's
    // feed says it (the host is who is looking for one); every other producer leaves it false.
    bool SeekingReplacement = false,
    // #7673 — the leader's confidentiality switch (ScheduleSlot.Confidential), set only by the producers that need it (GetSlotsByIdsQuery, for the visit counts and the overview); every other leaves it false.
    bool Confidential = false,
    // #11745 — the person who owns the class when it is a practitioner's own (in a hall or not); null for a studio's class. Set only by GetSlotsByIdsQuery, for the payment rules a teacher keeps herself.
    Guid? PractitionerOwnerActorId = null,
    // D49-D8 (#7669) — the one other discipline of a class of two (see SlotSecondDiscipline); null for a class of one. The class's own discipline stays in Discipline.
    string? SecondDiscipline = null);
