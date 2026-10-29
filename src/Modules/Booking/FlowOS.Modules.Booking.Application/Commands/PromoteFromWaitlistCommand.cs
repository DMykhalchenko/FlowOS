// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Commands;

// `CancelledBookingId` is the seat being offered: one cancellation frees one seat and may promote at
// most one person, however many times the event is delivered (#2575).
// `ExcludeEntryId` is the person whose offer of THIS seat just lapsed (#2602). They are back in the queue,
// at their position — but the seat they let go must go to the NEXT person, or the expiry job would hand it
// straight back to them every two hours forever, and the queue behind them would never move.
public sealed record PromoteFromWaitlistCommand(
    TenantId TenantId, SlotId SlotId, int SlotCapacity, DateTimeOffset SlotStartUtc, BookingId CancelledBookingId,
    WaitlistEntryId? ExcludeEntryId = null);

// Walks the queue in position order, skipping entries whose membership is expired/frozen and clients who
// already hold an active booking for the slot (#8667): a promotion holds no seat, so a queued client can have
// booked directly, and offering them the seat would pass over the next person only for the accept to end in
// `booking.duplicate_active_booking`.
// Returns the promoted entry dto, or null when the queue is empty or all entries were skipped.
public sealed class PromoteFromWaitlistHandler
{
    private readonly IWaitlistRepository _waitlist;
    private readonly IBookingRepository _bookings;
    private readonly IMembershipValidationPort? _membershipValidation;
    private readonly TimeProvider _clock;

    public PromoteFromWaitlistHandler(
        IWaitlistRepository waitlist,
        IBookingRepository bookings,
        IMembershipValidationPort? membershipValidation = null,
        TimeProvider? clock = null)
    {
        _waitlist = waitlist;
        _bookings = bookings;
        _membershipValidation = membershipValidation;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<WaitlistDto?> HandleAsync(PromoteFromWaitlistCommand command, CancellationToken cancellationToken)
    {
        // THE SEAT IS ANSWERED ONCE (#2575). Delivery is at-least-once, and a promotion takes no seat
        // — the seat is not held (owner ruling 2026-07-12), so a replay still sees a free place and,
        // without this, would promote the NEXT person in line: marking them Promoted for a seat already
        // offered to someone else, and dropping them out of a queue that only ever reads Queued entries.
        //
        // The capacity count cannot carry this guard, and neither can TryPromote's Queued-check: that
        // one stops the SAME entry being promoted twice and says nothing about the next one.
        // The window floats with the start (#7676); a class that has begun has no seat to offer.
        var now = _clock.GetUtcNow();
        if (command.SlotStartUtc <= now)
            return null;

        var alreadyAnswered = await _waitlist
            .FindPromotedForBookingAsync(command.TenantId, command.CancelledBookingId, cancellationToken)
            .ConfigureAwait(false);

        if (alreadyAnswered is not null)
            return null;

        var confirmedCount = await _bookings
            .CountConfirmedForSlotAsync(command.TenantId, command.SlotId, cancellationToken)
            .ConfigureAwait(false);

        if (confirmedCount >= command.SlotCapacity)
            return null;

        var queue = await _waitlist
            .GetQueuedBySlotAsync(command.TenantId, command.SlotId, cancellationToken)
            .ConfigureAwait(false);

        foreach (var entry in queue)
        {
            if (command.ExcludeEntryId is { } excluded && entry.Id == excluded)
                continue;

            var alreadyBooked = await _bookings
                .HasActiveBookingForSlotAsync(command.TenantId, entry.Subject, command.SlotId, cancellationToken)
                .ConfigureAwait(false);

            if (alreadyBooked)
                continue;

            // DEC-282 (#8781) — an actor has no studio membership to be eligible on: a practitioner's class is not covered by one.
            var membershipValid = _membershipValidation is null
                || entry.SubjectKind == FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind.PlatformActor
                || await _membershipValidation.IsEligibleForPromotionAsync(command.TenantId, entry.ClientId.Value, cancellationToken)
                    .ConfigureAwait(false);

            if (entry.TryPromote(membershipValid, command.CancelledBookingId, command.SlotStartUtc, now))
            {
                // The pre-check above can be overtaken by a concurrent drain of the same cancellation,
                // so the DATABASE has the last word: the unique index refuses the second promotion for
                // one freed seat. A refusal is not an error — it means the seat was already offered, and
                // the right answer is to offer it to nobody else.
                return await _waitlist.TrySavePromotionAsync(entry, cancellationToken).ConfigureAwait(false)
                    ? WaitlistDto.From(entry)
                    : null;
            }
        }

        return null;
    }
}
