// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// #9039 — how many people are booked into a class, asked of the module that owns bookings. Scheduling does not know Booking (DEC-250 K4), so the question is a port answered in Web
// from Booking, the mirror of IHallRentalClosure. It is a port of the HANDLER, not a number on the command: a series edit runs the same command over every following class, and each
// of them has its own bookings.
public interface ISlotBookedCountReader
{
    Task<int> CountAsync(ScheduleSlotId slotId, CancellationToken cancellationToken);
}
