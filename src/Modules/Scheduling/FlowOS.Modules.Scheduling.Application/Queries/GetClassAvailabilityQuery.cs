// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

public sealed record GetClassAvailabilityQuery(TenantId TenantId, ScheduleSlotId SlotId);

public sealed class GetClassAvailabilityQueryHandler
{
    private readonly IScheduleSlotRepository _repository;

    public GetClassAvailabilityQueryHandler(IScheduleSlotRepository repository)
        => _repository = repository;

    public async Task<ClassAvailabilityDto?> HandleAsync(
        GetClassAvailabilityQuery query,
        Func<Guid, Task<int>> getConfirmedCount,
        CancellationToken cancellationToken)
    {
        var slot = await _repository.FindAsync(query.SlotId, query.TenantId, cancellationToken).ConfigureAwait(false);
        // #7306 — a draft with no time yet is not a class anyone can book: same answer as for no slot at all.
        if (slot is null || slot.TimeRange is null)
            return null;

        var bookedCount = await getConfirmedCount(slot.Id.Value).ConfigureAwait(false);
        return new ClassAvailabilityDto(
            slot.Id.Value,
            slot.ScheduledRange.StartUtc,
            slot.ScheduledRange.EndUtc,
            slot.Capacity ?? 0,
            bookedCount,
            slot.Capacity > bookedCount,
            slot.Status == ScheduleSlotStatus.BookingOpen);
    }
}
