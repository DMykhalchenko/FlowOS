// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Commands;

// #6311 — a teacher cancels a participant's booking on a venue-less class they own. There is no studio, so
// nothing here is keyed by a tenant: the booking is found through its slot (whose id the caller has already
// scoped to the viewer), and the authority is the slot's OWNER, reported by the caller and decided by the
// aggregate. SlotOwnerActorId is null when the slot is not practitioner-owned or does not exist — the
// aggregate refuses that the same way it refuses a different owner.
public sealed record CancelVenuelessBookingCommand(
    PlatformActorId ActingActorId,
    BookingId BookingId,
    SlotId SlotId,
    PlatformActorId? SlotOwnerActorId,
    DateTimeOffset ClassStartUtc,
    TimeSpan CancellationWindow,
    string ReasonCode,
    bool AllowAfterWindowWithoutRefund = false);

public sealed class CancelVenuelessBookingHandler
{
    private readonly IBookingRepository _repository;
    private readonly TimeProvider _clock;

    public CancelVenuelessBookingHandler(IBookingRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    // Returns nothing on purpose: BookingDto.From reads the aggregate's ClientId, which a venue-less booking
    // (a platform-actor subject) does not have and throws for — so a DTO here would fail AFTER the cancel
    // was already saved, reporting an error for work that succeeded.
    public async Task HandleAsync(
        CancelVenuelessBookingCommand command,
        CancellationToken cancellationToken)
    {
        // GetBySlotIdsAsync is cross-tenant by design (it is how the «Бронювання» cell reads); the slot id
        // is the scope, and a booking that is not on THIS slot is "not found" — never a way to reach another
        // class's booking by guessing its id.
        var booking = (await _repository.GetBySlotIdsAsync([command.SlotId], cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(b => b.Id == command.BookingId)
            ?? throw new InvalidOperationException("booking.not_found");

        booking.CancelAsSlotOwner(
            command.ActingActorId,
            command.SlotOwnerActorId,
            _clock.GetUtcNow(),
            command.ClassStartUtc,
            command.CancellationWindow,
            command.ReasonCode,
            command.AllowAfterWindowWithoutRefund);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
