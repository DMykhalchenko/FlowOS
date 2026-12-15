// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Commands;

// ClassStartBySlot: when each slot the retired account holds a seat of begins — Booking cannot ask Scheduling, so the caller brings it. A duplicate is cancelled only while its class
// is still to come; a slot missing from it is left alone, as before (#8674).
public sealed record MoveBookingSubjectsOnMergeCommand(
    Guid SurvivorAccountId, Guid RetiredAccountId, IReadOnlyDictionary<SlotId, DateTimeOffset>? ClassStartBySlot = null);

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
            // The survivor already holds a seat of the SAME class (#8674, DEC-137 §6, owner's O2): the retired person's duplicate is cancelled by the merge — the seat is released and
            // BookingCancelled reaches its consumers (refund, queue) — instead of staying two seats of one class. One row never blocks the others (§6 — re-runnable, not a dead end):
            // a duplicate of a class that has begun, or whose start the caller did not bring, is left where it is, as before. The DB-level unique index (ux_bookings_active_actor_slot)
            // is the backstop either way.
            var survivorAlreadyActiveHere = await _repository
                .HasActiveBookingForSlotByActorAsync(survivorActorId, booking.SlotId, cancellationToken)
                .ConfigureAwait(false);
            if (survivorAlreadyActiveHere)
            {
                if (command.ClassStartBySlot is not null && command.ClassStartBySlot.TryGetValue(booking.SlotId, out var classStart) && classStart > now)
                    booking.CancelBecauseAccountMergeDuplicate(now, classStart);
                continue;
            }

            booking.MoveSubjectToActor(survivorActorId, now);
        }

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
