using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// Event detail (F2 #1614 / shared with T1): the full view of one slot, resolved cross-tenant by id
// (opened from a platform-scoped feed or a calendar day). Returns null when the slot does not exist.
public sealed record GetEventDetailQuery(ScheduleSlotId SlotId);

public sealed class GetEventDetailHandler
{
    private readonly IScheduleSlotRepository _slots;
    private readonly IStudioInstructorRepository _instructors;
    private readonly IHallRepository _halls;

    public GetEventDetailHandler(IScheduleSlotRepository slots, IStudioInstructorRepository instructors, IHallRepository halls)
    {
        _slots = slots;
        _instructors = instructors;
        _halls = halls;
    }

    public async Task<EventDetailDto?> HandleAsync(GetEventDetailQuery query, CancellationToken cancellationToken)
    {
        var slot = await _slots.FindByIdAsync(query.SlotId, cancellationToken).ConfigureAwait(false);
        if (slot is null)
            return null;

        var instructorName = string.Empty;
        if (slot.InstructorId.HasValue)
        {
            var instructors = await _instructors
                .GetByIdsAsync([slot.InstructorId.Value], cancellationToken)
                .ConfigureAwait(false);
            instructorName = instructors.Count > 0 ? instructors[0].DisplayName : string.Empty;
        }

        // #2534 — every class has a space, so this is a lookup, not a maybe. A null name means the space
        // row is gone, not that the class was placeless.
        var hall = await _halls.FindAsync(slot.HallId, slot.TenantId, cancellationToken).ConfigureAwait(false);
        var hallName = hall?.Name;

        return new EventDetailDto(
            slot.Id.Value,
            slot.Title,
            slot.TimeRange.StartUtc,
            slot.TimeRange.EndUtc,
            slot.TenantId.Value,
            instructorName,
            slot.InstructorId?.Value,
            slot.Capacity,
            slot.Status.ToString(),
            hallName,
            slot.PriceKopecks,
            slot.Discipline,
            slot.Description,
            slot.CoverImageUrl);
    }
}
