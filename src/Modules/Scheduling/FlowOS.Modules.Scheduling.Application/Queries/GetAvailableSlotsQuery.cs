using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Scheduling.Application.Queries;

public sealed record GetAvailableSlotsQuery(TenantId TenantId, DateTimeOffset From, DateTimeOffset To);

public sealed class GetAvailableSlotsHandler
{
    private readonly IScheduleSlotRepository _repository;

    public GetAvailableSlotsHandler(IScheduleSlotRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<AvailableSlotDto>> HandleAsync(
        GetAvailableSlotsQuery query,
        Func<Guid, Task<int>> getConfirmedCount,
        CancellationToken cancellationToken)
    {
        var slots = await _repository
            .GetBookingOpenByDateRangeAsync(query.TenantId, query.From, query.To, cancellationToken)
            .ConfigureAwait(false);

        var result = new List<AvailableSlotDto>();
        foreach (var slot in slots)
        {
            var confirmed = await getConfirmedCount(slot.Id.Value).ConfigureAwait(false);
            var available = slot.Capacity - confirmed;
            if (available > 0)
                result.Add(new AvailableSlotDto(slot.Id.Value, slot.Title, slot.TimeRange.StartUtc, slot.TimeRange.EndUtc, slot.Capacity, available));
        }

        return result;
    }
}

public sealed record AvailableSlotDto(
    Guid Id,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Capacity,
    int Available);
