// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Commands;

// #7328 — the compensation for CreateWalkInBookingCommand: the booking was made, the presence mark that was
// to follow it in the same action was refused, so the booking is withdrawn. Not CancelBookingCommand: that is
// the person's own cancellation and is refused past the window, which a walk-in always is.
// `LeftUnmarked`: the host cancels, from «Walk-in без відмітки» (#7921), a walk-in nobody marked — not the automatic rollback, so no five-minute window.
public sealed record CancelWalkInBookingCommand(TenantId TenantId, BookingId BookingId, bool LeftUnmarked = false);

public sealed class CancelWalkInBookingHandler
{
    private readonly IBookingRepository _repository;
    private readonly TimeProvider _clock;

    public CancelWalkInBookingHandler(IBookingRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<BookingDto> HandleAsync(CancelWalkInBookingCommand command, CancellationToken cancellationToken)
    {
        var booking = await _repository.FindAsync(command.BookingId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("booking.not_found");

        if (command.LeftUnmarked)
            booking.CancelBecauseWalkInLeftUnmarked(_clock.GetUtcNow());
        else
            booking.CancelBecauseWalkInAdmissionFailed(_clock.GetUtcNow());

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return BookingDto.From(booking);
    }
}
