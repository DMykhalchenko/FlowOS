// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Commands;

// #2602 — end the promotions whose two-hour window has run out, and say which seats that frees.
//
// This command deliberately does NOT promote the next person. Promotion needs the slot's CAPACITY, which
// lives in Scheduling, and Booking may not reach across the boundary to get it — the two steps are composed
// in the Web layer, where cross-module composition belongs (#1904). So this returns the freed seats, and the
// caller offers them.
public sealed record ExpireWaitlistPromotionsCommand(DateTimeOffset Now);

// One lapsed offer: the seat that is unanswered again, and the person who must NOT be offered it a second
// time — they are back in the queue and will be offered the NEXT seat that frees, but not this one, or the
// job would hand it back to them every two hours and the queue behind them would never move.
public sealed record FreedSeat(TenantId TenantId, SlotId SlotId, BookingId CancelledBookingId, WaitlistEntryId LapsedEntryId);

public sealed class ExpireWaitlistPromotionsHandler
{
    private readonly IWaitlistRepository _waitlist;

    public ExpireWaitlistPromotionsHandler(IWaitlistRepository waitlist) => _waitlist = waitlist;

    public async Task<IReadOnlyList<FreedSeat>> HandleAsync(
        ExpireWaitlistPromotionsCommand command, CancellationToken cancellationToken)
    {
        var expired = await _waitlist
            .GetExpiredPromotionsAsync(command.Now, cancellationToken)
            .ConfigureAwait(false);

        if (expired.Count == 0)
            return [];

        var freed = new List<FreedSeat>(expired.Count);

        foreach (var entry in expired)
        {
            // ExpirePromotion RELEASES PromotedForBookingId — which is exactly what lets the seat be offered
            // again, since that column is unique per tenant (#2575) and was the reason it could not be.
            var seat = entry.ExpirePromotion(command.Now);
            freed.Add(new FreedSeat(entry.TenantId, entry.SlotId, seat, entry.Id));
        }

        // Saved BEFORE anyone is promoted: the unique key must be free in the database by the time the next
        // promotion tries to take it, or the promotion would be refused by the very index that protects it.
        await _waitlist.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return freed;
    }
}
