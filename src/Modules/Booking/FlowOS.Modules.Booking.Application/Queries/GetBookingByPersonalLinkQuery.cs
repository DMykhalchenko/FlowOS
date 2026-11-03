// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Queries;

public sealed record GetBookingByPersonalLinkQuery(string Token);

// What the holder of a personal link is told about the booking and nothing more: which booking, whose tenant, which
// class and whether it still stands. Cancelling goes through the ordinary CancelBookingHandler with these ids.
public sealed record BookingPersonalLinkView(BookingId BookingId, TenantId TenantId, SlotId SlotId, bool IsCancelled, bool ReturnedFromProvider = false);

public sealed class GetBookingByPersonalLinkHandler
{
    private readonly IBookingRepository _repository;
    private readonly TimeProvider _clock;

    public GetBookingByPersonalLinkHandler(IBookingRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<BookingPersonalLinkView?> HandleAsync(GetBookingByPersonalLinkQuery query, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(query.Token))
            return null;

        var booking = await _repository.FindByPersonalLinkHashAsync(BookingPersonalLink.Hash(query.Token), cancellationToken)
            .ConfigureAwait(false);
        return booking is { TenantIdOrNull: { } tenantId }
            ? new BookingPersonalLinkView(booking.Id, tenantId, booking.SlotId, booking.Status == Domain.Entities.BookingStatus.Cancelled,
                // #9373 — «just back from the provider» is the server's record of a spent return key, never a query the caller types.
                booking.ReturnedAtUtc is { } returned && _clock.GetUtcNow() - returned < BookingPersonalLink.ReturnedWindow)
            : null;
    }
}
