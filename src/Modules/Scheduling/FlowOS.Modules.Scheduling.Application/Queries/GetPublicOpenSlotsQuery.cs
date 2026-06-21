namespace FlowOS.Modules.Scheduling.Application.Queries;

// Platform-wide discovery (#1496): all BookingOpen slots regardless of tenant,
// used by the /discover page. Instructor names resolved from the studio roster.
public sealed record GetPublicOpenSlotsQuery(DateTimeOffset From, DateTimeOffset To);

public sealed class GetPublicOpenSlotsHandler
{
    private readonly IScheduleSlotRepository _slots;
    private readonly IStudioInstructorRepository _instructors;

    public GetPublicOpenSlotsHandler(IScheduleSlotRepository slots, IStudioInstructorRepository instructors)
    {
        _slots = slots;
        _instructors = instructors;
    }

    public async Task<IReadOnlyList<PublicSlotDto>> HandleAsync(
        GetPublicOpenSlotsQuery query,
        CancellationToken cancellationToken)
    {
        var slots = await _slots
            .GetAllBookingOpenByDateRangeAsync(query.From, query.To, cancellationToken)
            .ConfigureAwait(false);

        if (slots.Count == 0) return [];

        var instructorIds = slots
            .Where(s => s.InstructorId.HasValue)
            .Select(s => s.InstructorId!.Value)
            .Distinct()
            .ToList();

        var instructorMap = new Dictionary<Domain.ValueObjects.StudioInstructorId, string>();
        if (instructorIds.Count > 0)
        {
            var instructors = await _instructors
                .GetByIdsAsync(instructorIds, cancellationToken)
                .ConfigureAwait(false);
            foreach (var inst in instructors)
                instructorMap[inst.Id] = inst.DisplayName;
        }

        return slots
            .Select(s => new PublicSlotDto(
                s.Id.Value,
                s.TenantId.Value,
                s.Title,
                s.TimeRange.StartUtc,
                s.TimeRange.EndUtc,
                s.Capacity,
                s.InstructorId.HasValue
                    ? instructorMap.GetValueOrDefault(s.InstructorId.Value)
                    : null))
            .ToList();
    }
}

public sealed record PublicSlotDto(
    Guid SlotId,
    Guid TenantId,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Capacity,
    string? InstructorDisplayName);
