// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Commands;

// DEC-405 (#10302) — the choices the person cancelling a class made in the confirmation sheet, recorded on each
// booking BEFORE the class is cancelled, so the cancellation consumer finds them. A booking absent from the map
// keeps no choice, which means a refund. Keyed by the slot like CancelBookingsForCancelledSlotCommand: the caller
// has already authorised the cancellation of this slot; TenantId (null for a venue-less class) is the second fence:
// a booking of another tenant is never touched, even if its id is in the map.
public sealed record ChooseClassCancelOutcomesCommand(
    TenantId? TenantId, SlotId SlotId, IReadOnlyDictionary<BookingId, ClassCancelOutcome> Outcomes);

public sealed class ChooseClassCancelOutcomesHandler
{
    private readonly IBookingRepository _repository;

    public ChooseClassCancelOutcomesHandler(IBookingRepository repository) => _repository = repository;

    public async Task<int> HandleAsync(ChooseClassCancelOutcomesCommand command, CancellationToken cancellationToken)
    {
        if (command.Outcomes.Count == 0)
        {
            return 0;
        }

        var bookings = await _repository.GetBySlotIdsAsync([command.SlotId], cancellationToken).ConfigureAwait(false);
        var chosen = 0;
        foreach (var booking in bookings.Where(b => b.Status != BookingStatus.Cancelled && b.TenantIdOrNull == command.TenantId))
        {
            if (command.Outcomes.TryGetValue(booking.Id, out var outcome))
            {
                booking.ChooseClassCancelOutcome(outcome);
                chosen++;
            }
        }

        if (chosen > 0)
        {
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return chosen;
    }
}
