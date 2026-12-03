// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Notifications.ActionItems;

namespace FlowOS.Web.Booking;

// A seat an offer has just released — because it lapsed (WaitlistPromotionExpiryWorker) or because the person said no
// (StudentWaitlistClient.DeclineOfferAsync, #7353) — is offered to the next person in the queue. The two callers share
// this so that they cannot drift into disagreeing about what a freed seat is owed (#8668).
//
// It lives in Web because it composes two modules: Booking ends the offer, Scheduling knows the slot's capacity, and Web
// is the only place allowed to hold both (#1904).
public sealed class WaitlistSeatOfferer
{
    private readonly PromoteFromWaitlistHandler _promote;
    private readonly GetClassAvailabilityQueryHandler _availability;
    private readonly IBookingRepository _bookings;

    public WaitlistSeatOfferer(
        PromoteFromWaitlistHandler promote, GetClassAvailabilityQueryHandler availability, IBookingRepository bookings)
    {
        _promote = promote;
        _availability = availability;
        _bookings = bookings;
    }

    // #12111 — the seats of offers a merge withdrew (MoveWaitlistEntriesOnMergeHandler): each goes to the next person, like a declined one. The merge has
    // already committed, and a redelivery would find no offer left to withdraw, so a failure here is logged per seat and never fails the merge — the
    // same choice StudentWaitlistClient.DeclineOfferAsync makes for a refusal.
    //
    // The «take the seat» item of the withdrawn offer is closed HERE, not left to the WaitlistPromotionDeclined consumer: that one resolves it for the
    // retired recipient when the event drains, and by then the notifications step of the same merge has moved the item onto the survivor (the client
    // merge runs it after the queue step; the account merge runs it in a sibling handler, in no fixed order). So it is closed for the retired recipient
    // now, and for the survivor as well unless the survivor holds a live offer of their own for that class — whose item is theirs and stays.
    public static async Task OfferMergeFreedAsync(
        IServiceProvider sp, IReadOnlyList<FreedSeat> freed, BookingSubject retired, BookingSubject survivor, ILogger logger, CancellationToken cancellationToken)
    {
        if (freed.Count == 0)
            return;

        var offerer = sp.GetRequiredService<WaitlistSeatOfferer>();
        var resolve = sp.GetRequiredService<ResolveActionItemsHandler>();
        var waitlist = sp.GetRequiredService<IWaitlistRepository>();
        var clock = sp.GetRequiredService<TimeProvider>();
        foreach (var seat in freed)
        {
            // Two attempts, not one: an item that could not be closed must not keep the seat from the next person.
            try
            {
                await CloseTakeSeatAsync(resolve, seat, retired, clock, cancellationToken).ConfigureAwait(false);
                if (await waitlist.FindPromotedAsync(seat.TenantId, survivor, seat.SlotId, cancellationToken).ConfigureAwait(false) is null)
                    await CloseTakeSeatAsync(resolve, seat, survivor, clock, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "The «take the seat» item of offer {EntryId} withdrawn at a merge could not be closed", seat.LapsedEntryId.Value);
            }

            try
            {
                await offerer.OfferOnwardAsync(seat, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Seat of offer {EntryId} withdrawn at a merge could not be offered onward", seat.LapsedEntryId.Value);
            }
        }
    }

    private static Task<int> CloseTakeSeatAsync(
        ResolveActionItemsHandler resolve, FreedSeat seat, BookingSubject recipient, TimeProvider clock, CancellationToken cancellationToken) =>
        resolve.HandleAsync(
            new ResolveActionItemsCommand(
                ActionItemType.TakeSeat, ActionItemSubjectKind.Slot, seat.SlotId.Value, clock.GetUtcNow(),
                RecipientRef: WaitlistRecipient.Of(recipient.Kind, recipient.Id).ToString()),
            cancellationToken);

    public async Task OfferOnwardAsync(FreedSeat seat, CancellationToken cancellationToken)
    {
        // Scheduling names the slot in its own language (ScheduleSlotId), Booking in its own (SlotId) — the same guid,
        // deliberately not the same type. That separation IS the module boundary.
        var slot = await _availability
            .HandleAsync(
                new GetClassAvailabilityQuery(seat.TenantId, new ScheduleSlotId(seat.SlotId.Value)),
                id => _bookings.CountConfirmedForSlotAsync(seat.TenantId, new SlotId(id), cancellationToken),
                cancellationToken)
            .ConfigureAwait(false);

        // The slot is gone. The offer has still correctly ended, but there is no seat left to hand to anyone.
        if (slot is null)
            return;

        // #8668 — a cancelled (or paused, or draft) class is not a seat anyone can take: offering the next person a seat
        // of a class that will never happen is the defect.
        if (!slot.SlotStatusIsBookingOpen)
            return;

        await _promote
            .HandleAsync(
                new PromoteFromWaitlistCommand(
                    seat.TenantId, seat.SlotId, slot.Capacity, slot.StartUtc, seat.CancelledBookingId,
                    ExcludeEntryId: seat.LapsedEntryId),
                cancellationToken)
            .ConfigureAwait(false);
    }
}
