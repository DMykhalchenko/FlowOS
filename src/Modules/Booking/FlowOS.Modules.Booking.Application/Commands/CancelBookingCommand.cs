// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Commands;

public sealed record CancelBookingCommand(
    TenantId TenantId,
    BookingId BookingId,
    DateTimeOffset ClassStartUtc,
    TimeSpan CancellationWindow,
    string ReasonCode,
    bool AllowAfterWindowWithoutRefund = false);

public sealed class CancelBookingHandler
{
    private readonly IBookingRepository _repository;
    private readonly TimeProvider _clock;

    public CancelBookingHandler(IBookingRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<BookingDto> HandleAsync(
        CancelBookingCommand command,
        CancellationToken cancellationToken)
    {
        var booking = await _repository.FindAsync(command.BookingId, command.TenantId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException("booking.not_found");

        booking.Cancel(_clock.GetUtcNow(), command.ClassStartUtc, command.CancellationWindow, command.ReasonCode, command.AllowAfterWindowWithoutRefund);

        // Asked BEFORE the save: the outbox interceptor drains the aggregate's events inside SaveChanges, and the
        // flag is read off the event the cancellation raised.
        var withoutRefund = booking.CancelledWithoutRefund;

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return BookingDto.From(booking) with { CancelledWithoutRefund = withoutRefund };
    }
}
