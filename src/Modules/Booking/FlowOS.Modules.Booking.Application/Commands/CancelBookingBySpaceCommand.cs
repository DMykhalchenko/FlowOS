// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Commands;

// #12188 / D52-X65 item 2 — the space cancels one person's booking. The caller (Web) has proved the viewer runs this space and reads the slot's start: Booking does not
// see Scheduling. The booking must be on that slot, so a booking id from another class cannot ride on this class's authority.
public sealed record CancelBookingBySpaceCommand(TenantId TenantId, BookingId BookingId, SlotId SlotId, DateTimeOffset ClassStartUtc);

public sealed class CancelBookingBySpaceHandler
{
    private readonly IBookingRepository _repository;
    private readonly TimeProvider _clock;

    public CancelBookingBySpaceHandler(IBookingRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<BookingDto> HandleAsync(CancelBookingBySpaceCommand command, CancellationToken cancellationToken)
    {
        var booking = await _repository.FindAsync(command.BookingId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("booking.not_found");
        if (booking.SlotId != command.SlotId)
            throw new InvalidOperationException("booking.not_found");

        booking.CancelBySpace(_clock.GetUtcNow(), command.ClassStartUtc);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return BookingDto.From(booking);
    }
}
