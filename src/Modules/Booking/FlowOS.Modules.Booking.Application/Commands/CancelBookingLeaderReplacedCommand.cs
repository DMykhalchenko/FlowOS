// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Commands;

// DEC-255 D21-S5/K10 / #7427 — a student leaves a class whose leader was replaced after they booked it, outside the ordinary participant window (the family
// «заняття змінено хостом», with #7385). The caller (Web) reads the slot, and hands over its start and when its leader was last replaced (`null` = never): Booking does
// not see Scheduling.
public sealed record CancelBookingLeaderReplacedCommand(
    TenantId TenantId,
    BookingId BookingId,
    DateTimeOffset ClassStartUtc,
    DateTimeOffset? SlotLeaderReplacedAtUtc);

public sealed class CancelBookingLeaderReplacedHandler
{
    private readonly IBookingRepository _repository;
    private readonly TimeProvider _clock;

    public CancelBookingLeaderReplacedHandler(IBookingRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<BookingDto> HandleAsync(CancelBookingLeaderReplacedCommand command, CancellationToken cancellationToken)
    {
        var booking = await _repository.FindAsync(command.BookingId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("booking.not_found");

        booking.CancelBecauseLeaderReplaced(_clock.GetUtcNow(), command.ClassStartUtc, command.SlotLeaderReplacedAtUtc);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return BookingDto.From(booking);
    }
}
