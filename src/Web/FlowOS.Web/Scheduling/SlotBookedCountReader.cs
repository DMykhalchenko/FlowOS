// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Scheduling;

/// <summary>
/// #9039 — answers Scheduling's <see cref="ISlotBookedCountReader"/> from Booking, the same count the class's «Записані» line shows. The count is by slot
/// id alone, as the feed's own enrichment is: a venue-less class has no studio to ask in, and a slot id is global.
/// </summary>
public sealed class SlotBookedCountReader : ISlotBookedCountReader
{
    private readonly IBookingRepository _bookings;

    public SlotBookedCountReader(IBookingRepository bookings) => _bookings = bookings;

    public async Task<int> CountAsync(ScheduleSlotId slotId, CancellationToken cancellationToken)
    {
        var slot = new SlotId(slotId.Value);
        var counts = await _bookings.CountConfirmedForSlotsAsync([slot], cancellationToken).ConfigureAwait(false);
        return counts.GetValueOrDefault(slot);
    }
}
