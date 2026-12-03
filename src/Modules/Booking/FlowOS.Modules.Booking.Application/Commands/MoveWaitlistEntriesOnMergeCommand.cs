// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Commands;

// Moved = places now on the survivor (every retired place, a closed duplicate included); Removed = queue places closed as duplicates (the retired one, or
// the survivor's own that a moved offer replaced).
// Freed = the seats of retired offers withdrawn at the merge (#12111); the caller offers each to the next person (WaitlistSeatOfferer), which needs
// the slot's capacity from Scheduling and so cannot happen here.
public sealed record MoveWaitlistEntriesOnMergeResult(int Moved, int Removed, IReadOnlyList<FreedSeat> Freed);

// #12078 — this module's queue step of both merges: the host's of two clients (#7486, ClientsMerged) and the operator's of two accounts (#6092,
// PlatformAccountsMerged). Without it a freed seat was offered to the merged-away record, whose address is a tombstone, and the person never saw it.
//
// Run AFTER the bookings step of the same merge, so the survivor's active bookings it asks about include the ones just moved. Re-runnable: the
// retired subject's places are read fresh, so a redelivery finds nothing left.
//
// One subject waits for a class once. So a retired place that is still open meets the survivor's own as follows:
//   - retired Queued, and the survivor already waits for that class (queued or offered) or holds an active booking for it: the retired place is
//     closed (MergedDuplicateReason) and then moved as history — the survivor's wins, as for bookings;
//   - retired Promoted (a live offer of a seat), and the survivor already holds an active booking for that class or an offer of their own (#12111):
//     the survivor cannot take a second seat, so the retired offer is withdrawn and its seat returned in Freed, then moved as history;
//   - retired Promoted otherwise: it moves, since the offer is further ahead than any queue place, and a survivor's Queued place for the same class is
//     closed as the duplicate.
public sealed class MoveWaitlistEntriesOnMergeHandler
{
    private readonly IWaitlistRepository _waitlist;
    private readonly IBookingRepository _bookings;
    private readonly TimeProvider _clock;

    public MoveWaitlistEntriesOnMergeHandler(IWaitlistRepository waitlist, IBookingRepository bookings, TimeProvider clock)
    {
        _waitlist = waitlist;
        _bookings = bookings;
        _clock = clock;
    }

    public async Task<MoveWaitlistEntriesOnMergeResult> ForClientsAsync(
        TenantId tenantId, ClientId survivor, ClientId retired, CancellationToken cancellationToken)
    {
        var entries = await _waitlist.GetAllByClientAsync(tenantId, retired, cancellationToken).ConfigureAwait(false);
        return await MoveAsync(
            entries, BookingSubject.OfClient(survivor),
            slot => _bookings.HasActiveBookingForSlotByClientAsync(tenantId, survivor, slot, cancellationToken),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<MoveWaitlistEntriesOnMergeResult> ForActorsAsync(
        PlatformActorId survivor, PlatformActorId retired, CancellationToken cancellationToken)
    {
        var entries = await _waitlist.GetAllByActorAcrossTenantsAsync(retired, cancellationToken).ConfigureAwait(false);
        return await MoveAsync(
            entries, BookingSubject.OfActor(survivor),
            slot => _bookings.HasActiveBookingForSlotByActorAsync(survivor, slot, cancellationToken),
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<MoveWaitlistEntriesOnMergeResult> MoveAsync(
        IReadOnlyList<WaitlistEntry> entries, BookingSubject survivor, Func<SlotId, Task<bool>> survivorHoldsBooking, CancellationToken cancellationToken)
    {
        if (entries.Count == 0)
            return new MoveWaitlistEntriesOnMergeResult(0, 0, []);

        var now = _clock.GetUtcNow();
        var moved = 0;
        var removed = 0;
        var freed = new List<FreedSeat>();
        foreach (var entry in entries)
        {
            if (entry.Status is WaitlistStatus.Queued or WaitlistStatus.Promoted)
            {
                var survivorQueued = await _waitlist.FindQueuedAsync(entry.TenantId, survivor, entry.SlotId, cancellationToken).ConfigureAwait(false);

                if (entry.Status == WaitlistStatus.Queued)
                {
                    var survivorWaitsOrHolds = survivorQueued is not null
                        || await _waitlist.FindPromotedAsync(entry.TenantId, survivor, entry.SlotId, cancellationToken).ConfigureAwait(false) is not null
                        || await survivorHoldsBooking(entry.SlotId).ConfigureAwait(false);
                    if (survivorWaitsOrHolds)
                    {
                        // Closed, then moved like any closed place: it is the survivor's history now, and a redelivery finds nothing on the retired subject.
                        entry.Remove(WaitlistEntry.MergedDuplicateReason, now);
                        removed++;
                    }
                }
                else if (await _waitlist.FindPromotedAsync(entry.TenantId, survivor, entry.SlotId, cancellationToken).ConfigureAwait(false) is not null
                         || await survivorHoldsBooking(entry.SlotId).ConfigureAwait(false))
                {
                    freed.Add(new FreedSeat(entry.TenantId, entry.SlotId, entry.WithdrawOfferOnMerge(now), entry.Id));
                    removed++;
                }
                else if (survivorQueued is not null)
                {
                    survivorQueued.Remove(WaitlistEntry.MergedDuplicateReason, now);
                    removed++;
                }
            }

            entry.MoveSubjectOnMerge(survivor, now);
            moved++;
        }

        await _waitlist.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new MoveWaitlistEntriesOnMergeResult(moved, removed, freed);
    }
}
