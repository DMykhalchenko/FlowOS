// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Domain.Entities;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// Teacher «Актуальне» commitments (#2100): the teacher's OWN led classes over a window — past attended
// + future scheduled, non-cancelled (not just the forward booking-open ones the «Розклад» lens shows).
// Scoped to the teacher's own linked instructor records, mirroring GetTeacherFeed — PLUS (#6520) every
// slot the teacher OWNS directly (SlotOwner.Practitioner: venue-less/hoteling, DEC-107/DEC-119), which
// carries no instructor-roster row at all. Before #6520 a practitioner with zero StudioInstructor links
// anywhere (the DEC-107 target audience) got `instructors.Count == 0` and an empty commitments list no
// matter how many venue-less classes they had actually created.
public sealed record GetTeacherCommitmentsQuery(
    PlatformActorId TeacherActorId,
    DateTimeOffset From,
    DateTimeOffset To);

public sealed class GetTeacherCommitmentsHandler
{
    private readonly IStudioInstructorRepository _instructors;
    private readonly IScheduleSlotRepository _slots;

    public GetTeacherCommitmentsHandler(IStudioInstructorRepository instructors, IScheduleSlotRepository slots)
    {
        _instructors = instructors;
        _slots = slots;
    }

    public async Task<IReadOnlyList<FeedSlotDto>> HandleAsync(
        GetTeacherCommitmentsQuery query,
        CancellationToken cancellationToken)
    {
        var instructors = await _instructors
            .GetByLinkedActorIdsAsync([query.TeacherActorId], cancellationToken)
            .ConfigureAwait(false);

        var instructorIds = instructors.Select(i => i.Id).ToList();
        // #6520 — owned-or-led, same union GetTeacherSlotsInWindowQuery already uses for «Бронювання»/
        // «Черга» (#6294). Unlike that query this cell wants non-cancelled only (a cancelled class is
        // not a live commitment), matching the pre-#6520 GetByInstructorIdsAndDateRangeAsync filter.
        var slots = (await _slots
            .GetOwnedOrLedInWindowAsync(query.TeacherActorId, instructorIds, query.From, query.To, cancellationToken)
            .ConfigureAwait(false))
            .Where(s => s.Status != ScheduleSlotStatus.Cancelled)
            // A draft of a request to a foreign studio (DEC-373) is not a commitment yet: «Календар» draws it from GetMyHostingRequestsHandler (#8266), and a second row here showed it twice (#8538).
            .Where(s => !s.IsHostingRequestDraft)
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
