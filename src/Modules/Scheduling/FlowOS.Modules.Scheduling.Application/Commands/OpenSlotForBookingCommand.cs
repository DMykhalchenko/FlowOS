// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

public sealed record OpenSlotForBookingCommand(TenantId TenantId, ScheduleSlotId SlotId);

public sealed class OpenSlotForBookingHandler
{
    private readonly IScheduleSlotRepository _repository;
    private readonly IHallRepository? _halls;

    // `halls` is optional so a caller that only ever opens slots created whole (the seed scenarios, which never
    // pass through a draft) needs nothing more; the container supplies it.
    public OpenSlotForBookingHandler(IScheduleSlotRepository repository, IHallRepository? halls = null)
    {
        _repository = repository;
        _halls = halls;
    }

    public async Task<ScheduleSlotDto> HandleAsync(
        OpenSlotForBookingCommand command,
        CancellationToken cancellationToken)
    {
        var slot = await _repository.FindAsync(command.SlotId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("schedule.slot_not_found");

        // #7306 — a slot born as a draft has not had its hall checked (capacity against the hall, the hall's name for
        // ScheduleCreated); the caller has it, so the aggregate gets it. A slot created whole passed that at Create.
        int? hallCapacity = null;
        string? hallName = null;
        if (slot.CreationPending && slot.HallId is { } hallId)
        {
            // Fail closed: Create throws hall_not_found for a hall that is not the tenant's, and a draft that skipped
            // the hall check would open over a capacity nobody compared. A handler built without the hall repository
            // can only open slots that were created whole.
            var halls = _halls ?? throw new InvalidOperationException("schedule.hall_not_found");
            var hall = await halls.FindAsync(hallId, command.TenantId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("schedule.hall_not_found");
            hallCapacity = hall.Capacity;
            hallName = hall.Name;
        }

        slot.OpenBooking(hallCapacity: hallCapacity, location: hallName);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ScheduleSlotDto.From(slot);
    }
}
