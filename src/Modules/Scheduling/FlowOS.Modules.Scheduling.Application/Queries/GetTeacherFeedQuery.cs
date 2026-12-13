// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Domain.Entities;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// Teacher Feed (F1a, #1624): the actor's OWN upcoming booking-open slots — the classes they
// instruct. Mirrors the student feed projection but scoped to the teacher's own linked
// instructor records rather than followed teachers — PLUS (#6520) slots the teacher OWNS directly
// (SlotOwner.Practitioner: venue-less/hoteling, DEC-107/DEC-119), which have no instructor-roster
// row and so were invisible here even though CreateScheduleSlotCommand opens them for booking by
// default (#3659).
public sealed record GetTeacherFeedQuery(
    PlatformActorId TeacherActorId,
    DateTimeOffset From,
    DateTimeOffset To);

public sealed class GetTeacherFeedHandler
{
    private readonly IStudioInstructorRepository _instructors;
    private readonly IScheduleSlotRepository _slots;

    public GetTeacherFeedHandler(IStudioInstructorRepository instructors, IScheduleSlotRepository slots)
    {
        _instructors = instructors;
        _slots = slots;
    }

    public async Task<IReadOnlyList<FeedSlotDto>> HandleAsync(
        GetTeacherFeedQuery query,
        CancellationToken cancellationToken)
    {
        var instructors = await _instructors
            .GetByLinkedActorIdsAsync([query.TeacherActorId], cancellationToken)
            .ConfigureAwait(false);

        var instructorIds = instructors.Select(i => i.Id).ToList();
        // #6520 — owned-or-led (#6294's union), narrowed to BookingOpen to keep this cell's own
        // "upcoming bookable" contract: GetOwnedOrLedInWindowAsync returns every status.
        var slots = (await _slots
            .GetOwnedOrLedInWindowAsync(query.TeacherActorId, instructorIds, query.From, query.To, cancellationToken)
            .ConfigureAwait(false))
            .Where(s => s.Status is ScheduleSlotStatus.BookingOpen or ScheduleSlotStatus.Paused or ScheduleSlotStatus.Alarm)
            .ToList();

        var instructorMap = instructors.ToDictionary(i => i.Id);

        return slots
            .Select(s =>
            {
                var instructor = s.InstructorId.HasValue && instructorMap.TryGetValue(s.InstructorId.Value, out var inst)
                    ? inst
                    : null;
                return new FeedSlotDto(
                    s.Id.Value,
                    s.Title,
                    s.ScheduledRange.StartUtc,
                    s.ScheduledRange.EndUtc,
                    s.TenantId?.Value,
                    instructor?.DisplayName ?? string.Empty,
                    s.Capacity ?? 0,
                    s.HallId?.Value,
                    instructor?.LinkedActorId?.Value,
                    s.Discipline,
                    s.EventType.ToString(),
                    s.Format.ToString(),
                    s.OriginalStart,
                    s.ResumeAtUtc,
                    s.Status.ToString(),
                    LeaderReplaced: s.LeaderReplaced,
                    SecondDiscipline: SlotSecondDiscipline.Of(s));
            })
            .OrderBy(s => s.StartUtc)
            .ToList();
    }
}
