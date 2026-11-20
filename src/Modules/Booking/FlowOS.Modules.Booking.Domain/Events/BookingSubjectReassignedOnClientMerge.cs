// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Domain.Events;

// #7486 / DEC-277 item 5 — this module's step of the host's merge of two clients: a booking of the retired client now
// belongs to the survivor. The client ids are opaque; the event carries no personal data.
public sealed record BookingSubjectReassignedOnClientMerge(
    BookingId BookingId,
    ClientId SurvivorClientId,
    ClientId RetiredClientId,
    DateTimeOffset OccurredAtUtc);
