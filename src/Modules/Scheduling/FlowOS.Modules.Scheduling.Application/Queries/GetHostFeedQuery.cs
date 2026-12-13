// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// Host Feed (F1a, #1624): the studio's (tenant's) own upcoming booking-open slots, across all
// instructors. Tenant-scoped — a host sees only their studio's schedule.
public sealed record GetHostFeedQuery(
    TenantId TenantId,
    DateTimeOffset From,
    DateTimeOffset To,
    // #8134 — also list a PAUSED class (D13-R3 «пауза · продовжимо о …»): a running class the host stopped is not BookingOpen, so without it the one-line class row had no class to
    // say «пауза» on. Off by default so every other consumer of this feed reads what it always read; the Web host's feed turns it on (#8134).
    bool IncludePaused = false);

public sealed class GetHostFeedHandler
{
    private readonly IScheduleSlotRepository _slots;
    private readonly IStudioInstructorRepository _instructors;
    private readonly ISubstitutionRequestRepository? _substitutions;

    // `substitutions` is what lets the feed say «шукаємо заміну» (D21-S1); a caller with none leaves every row without it.
    public GetHostFeedHandler(IScheduleSlotRepository slots, IStudioInstructorRepository instructors, ISubstitutionRequestRepository? substitutions = null)
    {
        _slots = slots;
        _instructors = instructors;
        _substitutions = substitutions;
    }

    public async Task<IReadOnlyList<FeedSlotDto>> HandleAsync(
        GetHostFeedQuery query,
        CancellationToken cancellationToken)
    {
        // One query either way. The paused-inclusive read takes every slot of the window and keeps the two statuses, bounded like the open read (start < to).
        var slots = query.IncludePaused
            ? (await _slots.GetInWindowAsync(query.TenantId, query.From, query.To, cancellationToken).ConfigureAwait(false))
                .Where(s => s.Status is ScheduleSlotStatus.BookingOpen or ScheduleSlotStatus.Paused or ScheduleSlotStatus.Alarm or ScheduleSlotStatus.MovedPending && s.ScheduledRange.StartUtc < query.To)
                .ToList()
            : await _slots.GetBookingOpenByDateRangeAsync(query.TenantId, query.From, query.To, cancellationToken).ConfigureAwait(false);

        if (slots.Count == 0)
            return [];

        var instructorIds = slots
            .Where(s => s.InstructorId.HasValue)
            .Select(s => s.InstructorId!.Value)
            .Distinct()
            .ToList();

        var instructors = instructorIds.Count > 0
            ? await _instructors.GetByIdsAsync(instructorIds, cancellationToken).ConfigureAwait(false)
            : [];
        var instructorMap = instructors.ToDictionary(i => i.Id);
        var seeking = await SubstitutionSeeking.SlotIdsAsync(_substitutions, query.TenantId, slots, cancellationToken).ConfigureAwait(false);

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
                    s.AlarmSinceUtc,
                    s.LeaderReplaced,
                    seeking.Contains(s.Id),
                    SecondDiscipline: SlotSecondDiscipline.Of(s));
            })
            .OrderBy(s => s.StartUtc)
            .ToList();
    }
}
