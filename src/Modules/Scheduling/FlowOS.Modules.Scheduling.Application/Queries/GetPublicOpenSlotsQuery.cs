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

        var instructorMap = new Dictionary<Domain.ValueObjects.StudioInstructorId, (string DisplayName, Guid? ActorId)>();
        if (instructorIds.Count > 0)
        {
            var instructors = await _instructors
                .GetByIdsAsync(instructorIds, cancellationToken)
                .ConfigureAwait(false);
            // LinkedActorId is the practitioner's PlatformActorId (null until they consent, DEC-032).
            // The Web layer joins it to the practitioner profile for the teacher's aura + photo (#1987).
            foreach (var inst in instructors)
                instructorMap[inst.Id] = (inst.DisplayName, inst.LinkedActorId?.Value);
        }

        return slots
            .Select(s =>
            {
                var (name, actorId) = s.InstructorId.HasValue
                    ? instructorMap.GetValueOrDefault(s.InstructorId.Value)
                    : default;
                return new PublicSlotDto(
                    s.Id.Value,
                    s.TenantId.Value,
                    s.Title,
                    s.TimeRange.StartUtc,
                    s.TimeRange.EndUtc,
                    s.Capacity,
                    name,
                    actorId);
            })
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
    string? InstructorDisplayName,
    Guid? InstructorActorId);
