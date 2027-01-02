// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Application.Seats;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Modules.Booking.Application.Commands;

// #7328 / DEC-211 item 6 — the booking a conductor makes for a person who came without one, on a class that
// may already be under way. The slot facts are reported by the Web caller (Booking cannot see Scheduling), as
// for CreateBookingCommand — but there is no SlotStartUtc here: the start is exactly what this door does not
// ask about. Who may conduct the class is the caller's check, not the domain's.
public sealed record CreateWalkInBookingCommand(
    TenantId TenantId,
    ClientId ClientId,
    SlotId SlotId,
    int SlotCapacity,
    bool TenantSuspended,
    bool BookerIsSlotInstructor,
    bool SlotStatusIsBookingOpen,
    Guid? MembershipId = null,
    // #7370 — the class's format; a person admitted on the spot to a hybrid class is in the hall.
    ClassFormat SlotFormat = ClassFormat.InPerson,
    // #7673 (R1) — see CreateBookingCommand.SlotIsConfidential: this is the Client route too.
    bool SlotIsConfidential = false);

public sealed class CreateWalkInBookingHandler
{
    private readonly IBookingRepository _repository;
    private readonly IMembershipValidationPort? _membershipValidation;
    private readonly TimeProvider _clock;
    private readonly ISlotSeatRule? _seatRule;

    public CreateWalkInBookingHandler(
        IBookingRepository repository,
        IMembershipValidationPort? membershipValidation = null,
        TimeProvider? clock = null,
        ISlotSeatRule? seatRule = null)
    {
        _repository = repository;
        _membershipValidation = membershipValidation;
        _clock = clock ?? TimeProvider.System;
        _seatRule = seatRule;
    }

    public async Task<BookingDto> HandleAsync(CreateWalkInBookingCommand command, CancellationToken cancellationToken)
    {
        if (command.SlotIsConfidential)
            throw new InvalidOperationException(DomainErrorCodes.Booking.ConfidentialClassHasNoClient);

        if (_membershipValidation is not null)
        {
            await _membershipValidation.ValidateForBookingAsync(command.TenantId, command.MembershipId, command.SlotId.Value, cancellationToken)
                .ConfigureAwait(false);
        }

        var seatFormat = await _seatRule.SeatFormatAsync(command.SlotId, command.SlotFormat, cancellationToken).ConfigureAwait(false);

        // #6178 — the count and the save it justifies must not be separable by another booker.
        return await _repository.ExecuteUnderSlotCapacityLockAsync(command.SlotId, async ct =>
        {
            var duplicateActive = await _repository.HasActiveBookingForSlotAsync(
                command.TenantId, command.ClientId, command.SlotId, ct).ConfigureAwait(false);

            var confirmedCount = seatFormat == ClassFormat.Hybrid
                ? (await _repository.CountConfirmedInPersonForSlotsAsync([command.SlotId], ct).ConfigureAwait(false)).GetValueOrDefault(command.SlotId)
                : await _repository.CountConfirmedForSlotAsync(command.TenantId, command.SlotId, ct).ConfigureAwait(false);

            var now = _clock.GetUtcNow();
            var booking = BookingAggregate.CreateForWalkIn(
                command.TenantId, command.ClientId, command.SlotId, command.TenantSuspended,
                command.BookerIsSlotInstructor, command.SlotStatusIsBookingOpen, now, command.MembershipId, command.SlotFormat);
            booking.Confirm(command.SlotCapacity - confirmedCount, duplicateActive, now, seatFormat);

            await _repository.AddAsync(booking, ct).ConfigureAwait(false);
            await _repository.SaveChangesAsync(ct).ConfigureAwait(false);

            return BookingDto.From(booking);
        }, cancellationToken).ConfigureAwait(false);
    }
}
