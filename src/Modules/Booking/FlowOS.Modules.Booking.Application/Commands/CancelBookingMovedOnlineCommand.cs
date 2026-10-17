// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Commands;

// DEC-236 item 5 / #7385 — a student leaves a class that was moved online after they booked it, outside the ordinary participant window. The
// caller (Web) reads the slot, and hands over its start and when it was moved online (`null` = never): Booking does not see Scheduling.
public sealed record CancelBookingMovedOnlineCommand(
    TenantId TenantId,
    BookingId BookingId,
    DateTimeOffset ClassStartUtc,
    DateTimeOffset? SlotMovedOnlineAtUtc);

public sealed class CancelBookingMovedOnlineHandler
{
    private readonly IBookingRepository _repository;
    private readonly TimeProvider _clock;

    public CancelBookingMovedOnlineHandler(IBookingRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<BookingDto> HandleAsync(CancelBookingMovedOnlineCommand command, CancellationToken cancellationToken)
    {
        var booking = await _repository.FindAsync(command.BookingId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("booking.not_found");

        booking.CancelBecauseClassMovedOnline(_clock.GetUtcNow(), command.ClassStartUtc, command.SlotMovedOnlineAtUtc);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return BookingDto.From(booking);
    }
}
