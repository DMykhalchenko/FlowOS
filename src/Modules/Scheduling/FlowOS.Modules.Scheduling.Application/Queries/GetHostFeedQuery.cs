// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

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
        var slots = await _slots
            .GetBookingOpenByDateRangeAsync(query.TenantId, query.From, query.To, cancellationToken)
            .ConfigureAwait(false);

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
                    s.Format.ToString());
            })
            .OrderBy(s => s.StartUtc)
            .ToList();
    }
}
