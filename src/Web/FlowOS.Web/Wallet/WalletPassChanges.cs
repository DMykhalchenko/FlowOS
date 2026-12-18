// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Queries;

namespace FlowOS.Web.Wallet;

// Records that the pass of a booking, or of every booking of a class, shows something else now (#10876). A booking with no pass is skipped.
// Idempotent: the mark is the event's own time and never moves back.
public sealed class WalletPassChanges(IWalletPassRepository passes, IBookingRepository bookings)
{
    public Task MarkBookingAsync(Guid bookingId, DateTimeOffset occurredAtUtc, CancellationToken cancellationToken)
        => MarkAsync([bookingId], occurredAtUtc, cancellationToken);

    public async Task MarkClassAsync(Guid slotId, DateTimeOffset occurredAtUtc, CancellationToken cancellationToken)
    {
        // By class, not by tenant: a class with no studio has bookings too.
        var ofClass = await bookings.GetBySlotIdsAsync([new SlotId(slotId)], cancellationToken).ConfigureAwait(false);
        await MarkAsync(ofClass.Select(b => b.Id.Value), occurredAtUtc, cancellationToken).ConfigureAwait(false);
    }

    private async Task MarkAsync(IEnumerable<Guid> bookingIds, DateTimeOffset occurredAtUtc, CancellationToken cancellationToken)
    {
        var marked = false;
        foreach (var bookingId in bookingIds)
        {
            if (await passes.FindByBookingAsync(bookingId, cancellationToken).ConfigureAwait(false) is not { } pass)
                continue;

            pass.MarkChanged(occurredAtUtc);
            marked = true;
        }

        if (marked)
            await passes.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
