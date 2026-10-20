// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// Host Feed (F1a, #1624): the studio's (tenant's) own upcoming booking-open slots, across all
// instructors. Tenant-scoped — a host sees only their studio's schedule.
public sealed record GetHostFeedQuery(
    TenantId TenantId,
    DateTimeOffset From,
    DateTimeOffset To);

public sealed class GetHostFeedHandler
{
    private readonly IScheduleSlotRepository _slots;
    private readonly IStudioInstructorRepository _instructors;

    public GetHostFeedHandler(IScheduleSlotRepository slots, IStudioInstructorRepository instructors)
    {
        _slots = slots;
        _instructors = instructors;
    }

    public async Task<IReadOnlyList<FeedSlotDto>> HandleAsync(
        GetHostFeedQuery query,
        CancellationToken cancellationToken)
    {
        var open = await _slots
            .GetBookingOpenByDateRangeAsync(query.TenantId, query.From, query.To, cancellationToken)
            .ConfigureAwait(false);

        // #8134 — a PAUSED class is a running class (D13-R3 «пауза · продовжимо о …»), and it is not BookingOpen: without it the host's «Відкриті» lost the class the moment it
        // was paused, so the row that says «пауза» never had a class to sit on. The teacher's feed has listed Paused since #7309; this is the same rule for the host.
        var paused = (await _slots.GetInWindowAsync(query.TenantId, query.From, query.To, cancellationToken).ConfigureAwait(false))
            .Where(s => s.Status == ScheduleSlotStatus.Paused);
        var slots = open.Concat(paused).DistinctBy(s => s.Id).ToList();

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
                    s.Status.ToString());
            })
            .OrderBy(s => s.StartUtc)
            .ToList();
    }
}
