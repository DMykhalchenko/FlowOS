// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Queries;

// The class (slot id) each of a SET of bookings is for, in one round-trip and across tenants, without loading the aggregate — a screen that
// lists rows about bookings («Оплата очікується» is an item about one) wants the class's name and not the booking. A booking that does not
// exist is absent from the result.
//
// CROSS-TENANT BY DESIGN, and safe only on one precondition: the ids come from rows the caller was ALREADY allowed to read (the person's own
// action items). It is not a way to find a booking by guessing an id, and a caller must not feed it ids from a request.
public interface IBookingSlotLookup
{
    Task<IReadOnlyDictionary<BookingId, Guid>> GetSlotIdsAsync(
        IReadOnlyCollection<BookingId> ids, CancellationToken cancellationToken);
}
