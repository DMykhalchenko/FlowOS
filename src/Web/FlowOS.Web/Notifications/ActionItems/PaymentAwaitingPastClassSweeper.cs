// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using BookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;

namespace FlowOS.Web.Notifications.ActionItems;

// #9210 — an unpaid booking's «оплата очікується» item is a call to chase money for a class. Once the class is over there is nothing left to chase it FOR in «Потребує дії»,
// yet the item stayed open: its deadline is the pay-by time, which a space on Off/Optional payment does not have, so ActionItemExpiryWorker never saw it, and the only thing that
// closed it was a payment. This closes it by the clock, as Expired (an informational row, not one that says the person paid). The DEBT is not touched: the order still owes the
// money and the booking still shows it; only the call to action goes.
//
// Composed in Web because it spans Notifications (the item), Booking (which class the booking is for) and Scheduling (when it ends). Idempotent: closing a closed item changes nothing.
public sealed class PaymentAwaitingPastClassSweeper
{
    private readonly IActionItemRepository _items;
    private readonly IBookingSlotLookup _bookingSlots;
    private readonly IScheduleSlotEndLookup _slotEnds;
    private readonly ResolveActionItemsHandler _resolve;
    private readonly ILogger<PaymentAwaitingPastClassSweeper> _logger;

    public PaymentAwaitingPastClassSweeper(
        IActionItemRepository items, IBookingSlotLookup bookingSlots, IScheduleSlotEndLookup slotEnds, ResolveActionItemsHandler resolve,
        ILogger<PaymentAwaitingPastClassSweeper> logger)
    {
        _items = items;
        _bookingSlots = bookingSlots;
        _slotEnds = slotEnds;
        _resolve = resolve;
        _logger = logger;
    }

    // Returns how many bookings' items were closed this sweep. `now` is passed in so the boundary is testable.
    public async Task<int> SweepAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var bookingIds = await _items
            .GetOpenSubjectIdsAsync(ActionItemType.PaymentAwaiting, ActionItemSubjectKind.Booking, cancellationToken)
            .ConfigureAwait(false);
        if (bookingIds.Count == 0)
            return 0;

        var slotOf = await _bookingSlots.GetSlotIdsAsync([.. bookingIds.Select(id => new BookingId(id))], cancellationToken).ConfigureAwait(false);
        var ends = await _slotEnds.GetEndsAsync([.. slotOf.Values.Distinct().Select(id => new ScheduleSlotId(id))], cancellationToken).ConfigureAwait(false);

        var closed = 0;
        foreach (var bookingId in bookingIds)
        {
            if (!slotOf.TryGetValue(new BookingId(bookingId), out var slotId)
                || !ends.TryGetValue(new ScheduleSlotId(slotId), out var end)
                || end > now)
                continue;

            // One booking's failure must not starve the ones behind it: it stays a candidate every sweep.
            try
            {
                closed += await _resolve
                    .HandleAsync(
                        new ResolveActionItemsCommand(ActionItemType.PaymentAwaiting, ActionItemSubjectKind.Booking, bookingId, now, AsExpired: true),
                        cancellationToken)
                    .ConfigureAwait(false) > 0 ? 1 : 0;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "PaymentAwaitingPastClass: booking {BookingId} skipped this sweep.", bookingId);
            }
        }

        return closed;
    }
}
