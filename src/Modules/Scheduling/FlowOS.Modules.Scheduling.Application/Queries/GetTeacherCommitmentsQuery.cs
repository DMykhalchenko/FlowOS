// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// Teacher «Актуальне» commitments (#2100): the teacher's OWN led classes over a window — past attended
// + future scheduled, non-cancelled (not just the forward booking-open ones the «Розклад» lens shows).
// Scoped to the teacher's own linked instructor records, mirroring GetTeacherFeed.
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

        if (instructors.Count == 0)
            return [];

        var instructorIds = instructors.Select(i => i.Id).ToList();
        var slots = await _slots
            .GetByInstructorIdsAndDateRangeAsync(instructorIds, query.From, query.To, cancellationToken)
            .ConfigureAwait(false);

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
                    s.TimeRange.StartUtc,
                    s.TimeRange.EndUtc,
                    s.TenantId?.Value,
                    instructor?.DisplayName ?? string.Empty,
                    s.Capacity,
                    s.HallId?.Value,
                    instructor?.LinkedActorId?.Value,
                    s.Discipline);
            })
            .OrderBy(s => s.StartUtc)
            .ToList();
    }
}
