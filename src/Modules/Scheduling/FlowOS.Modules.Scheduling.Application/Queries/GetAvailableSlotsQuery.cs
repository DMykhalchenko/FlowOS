using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Scheduling.Application.Queries;

public sealed record GetAvailableSlotsQuery(TenantId TenantId, DateTimeOffset From, DateTimeOffset To);

public sealed class GetAvailableSlotsHandler
{
    private readonly IScheduleSlotRepository _repository;
    private readonly IStudioInstructorRepository _instructors;

    public GetAvailableSlotsHandler(IScheduleSlotRepository repository, IStudioInstructorRepository instructors)
    {
        _repository = repository;
        _instructors = instructors;
    }

    public async Task<IReadOnlyList<AvailableSlotDto>> HandleAsync(
        GetAvailableSlotsQuery query,
        Func<Guid, Task<int>> getConfirmedCount,
        CancellationToken cancellationToken)
    {
        var slots = await _repository
            .GetBookingOpenByDateRangeAsync(query.TenantId, query.From, query.To, cancellationToken)
            .ConfigureAwait(false);

        // #3635 — the roster is read ONCE per call and mapped in memory, not looked up per slot: a week of
        // classes is many slots over a handful of teachers, and a lookup per row would be the same query
        // repeated. Same module (Scheduling owns both the slot and the roster), so this crosses no boundary.
        var namesById = await InstructorNamesAsync(query.TenantId, _instructors, cancellationToken).ConfigureAwait(false);

        var result = new List<AvailableSlotDto>();
        foreach (var slot in slots)
        {
            var confirmed = await getConfirmedCount(slot.Id.Value).ConfigureAwait(false);
            var available = slot.Capacity - confirmed;
            if (available > 0)
                result.Add(new AvailableSlotDto(
                    slot.Id.Value, slot.Title, slot.TimeRange.StartUtc, slot.TimeRange.EndUtc,
                    slot.Capacity, available, InstructorName(slot.InstructorId, namesById)));
        }

        return result;
    }

    // A slot may carry no instructor at all (the field is nullable on the aggregate), and a roster entry
    // may have been removed after the slot was created. Both cases yield null — the row then reads exactly
    // as it did before this feature, which is the correct fallback: a public page must not invent a name.
    // Public rather than internal so the mapping can be asserted directly. It is the whole behaviour of
    // #3635 — a name, or deliberately nothing — and testing it only through a rendered card would mean a
    // green test whenever the row simply stopped showing teachers at all.
    public static string? InstructorName(
        Domain.ValueObjects.StudioInstructorId? instructorId, IReadOnlyDictionary<Guid, string> namesById) =>
        instructorId is { } id && namesById.TryGetValue(id.Value, out var name) ? name : null;

    public static async Task<IReadOnlyDictionary<Guid, string>> InstructorNamesAsync(
        TenantId tenantId, IStudioInstructorRepository instructors, CancellationToken cancellationToken)
    {
        var roster = await instructors.GetByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false);
        return roster.ToDictionary(i => i.Id.Value, i => i.DisplayName);
    }
}

// #3635 — InstructorName is LAST and OPTIONAL on purpose: a positional record is a public contract,
// and every existing construction site keeps compiling. Null means "this row cannot name a teacher" —
// either the slot carries no instructor, or the roster entry is gone — and a public row must then say
// nothing rather than invent one.
public sealed record AvailableSlotDto(
    Guid Id,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Capacity,
    int Available,
    string? InstructorName = null);
