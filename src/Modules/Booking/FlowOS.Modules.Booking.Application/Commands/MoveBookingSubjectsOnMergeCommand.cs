// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Queries;

namespace FlowOS.Modules.Booking.Application.Commands;

public sealed record MoveBookingSubjectsOnMergeCommand(Guid SurvivorAccountId, Guid RetiredAccountId);

// #6092, DEC-137 §4/§6 — this module's step of the orchestrated, re-runnable account merge: every
// venue-less (PlatformActor-subject) booking the retired account holds moves onto the survivor.
// Idempotent by construction, same shape as the sibling Telegram-binding step (#6113): reads the
// retired account's rows fresh on every call, so a redelivery of the same PlatformAccountsMerged
// (at-least-once, ADR-0015) finds nothing left to move and no-ops.
public sealed class MoveBookingSubjectsOnMergeHandler
{
    private readonly IBookingRepository _repository;
    private readonly TimeProvider _clock;

    public MoveBookingSubjectsOnMergeHandler(IBookingRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task HandleAsync(MoveBookingSubjectsOnMergeCommand command, CancellationToken cancellationToken)
    {
        var retiredActorId = PlatformActorId.From(command.RetiredAccountId);
        var bookings = await _repository.FindByActorSubjectAsync(retiredActorId, cancellationToken).ConfigureAwait(false);
        if (bookings.Count == 0)
            return; // Not every merged pair has a venue-less booking to move — a no-op, not a refusal.

        var survivorActorId = PlatformActorId.From(command.SurvivorAccountId);
        var now = _clock.GetUtcNow();
        foreach (var booking in bookings)
        {
            // A stale active booking for the survivor on the SAME slot the retired account also
            // booked must not block every other row in this step (DEC-137 §6 — re-runnable, not a
            // dead end): skip that one row rather than refusing the whole merge on it. The DB-level
            // unique index (ux_bookings_active_actor_slot) is the backstop either way.
            var survivorAlreadyActiveHere = await _repository
                .HasActiveBookingForSlotByActorAsync(survivorActorId, booking.SlotId, cancellationToken)
                .ConfigureAwait(false);
            if (survivorAlreadyActiveHere)
                continue;

            booking.MoveSubjectToActor(survivorActorId, now);
        }

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
