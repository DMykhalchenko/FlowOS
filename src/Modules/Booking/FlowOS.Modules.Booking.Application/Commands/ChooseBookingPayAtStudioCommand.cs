// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Commands;

// #8370 — the person took a seat and chose to settle it at the studio. The booking is found through its slot, as the venue-less commands do (the caller holds the id it was just given), and the call is
// idempotent: a second one is not a second fact.
public sealed record ChooseBookingPayAtStudioCommand(BookingId BookingId, SlotId SlotId);

public sealed class ChooseBookingPayAtStudioHandler
{
    private readonly IBookingRepository _repository;

    public ChooseBookingPayAtStudioHandler(IBookingRepository repository) => _repository = repository;

    public async Task HandleAsync(ChooseBookingPayAtStudioCommand command, CancellationToken cancellationToken)
    {
        var booking = (await _repository.GetBySlotIdsAsync([command.SlotId], cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(b => b.Id == command.BookingId)
            ?? throw new InvalidOperationException("booking.not_found");

        booking.ChoosePayAtStudio();
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
