// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Hiding;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Commands;

public sealed record JoinWaitlistCommand(
    TenantId TenantId,
    // DEC-282 (#8781) — who queues: a studio's client, or a person's PlatformActor under the hall's tenant (a practitioner's class in a hall).
    BookingSubject Subject,
    SlotId SlotId,
    int SlotCapacity,
    // #3067 — REQUIRED and positional; see CreateBookingCommand.SlotStartUtc for why it carries no default.
    DateTimeOffset SlotStartUtc,
    // #4350 — REQUIRED and positional, mirroring CreateBookingCommand.SlotStatusIsBookingOpen (#4343): the
    // STATUS half of IsBookableAt, one aggregate over. No default, for the same reason as SlotStartUtc above.
    bool SlotStatusIsBookingOpen,
    // #6379 — REQUIRED and positional, mirroring CreateBookingCommand.BookerIsSlotInstructor (#3006): no
    // default, so every caller must resolve and pass the real fact rather than silently opt out.
    bool BookerIsSlotInstructor,
    // #3745 — see WaitlistEntry.Join's tenantBookingClosed for why this trails and defaults false.
    bool TenantBookingClosed = false,
    // #4787 — see WaitlistEntry.Join's bookerEmailNotConfirmed for why this trails and defaults false.
    bool BookerEmailNotConfirmed = false,
    bool BookerPhoneNotConfirmed = false,
    // #5317 — see WaitlistEntry.Join's bookerHasVerifiedPhone.
    bool BookerHasVerifiedPhone = false,
    // #6767 — see WaitlistEntry.Join's slotIsIndividual.
    bool SlotIsIndividual = false)
{
    public JoinWaitlistCommand(
        TenantId TenantId, ClientId ClientId, SlotId SlotId, int SlotCapacity, DateTimeOffset SlotStartUtc,
        bool SlotStatusIsBookingOpen, bool BookerIsSlotInstructor, bool TenantBookingClosed = false,
        bool BookerEmailNotConfirmed = false, bool BookerPhoneNotConfirmed = false, bool BookerHasVerifiedPhone = false,
        bool SlotIsIndividual = false)
        : this(
            TenantId, BookingSubject.OfClient(ClientId), SlotId, SlotCapacity, SlotStartUtc, SlotStatusIsBookingOpen,
            BookerIsSlotInstructor, TenantBookingClosed, BookerEmailNotConfirmed, BookerPhoneNotConfirmed,
            BookerHasVerifiedPhone, SlotIsIndividual)
    {
    }
}

public sealed class JoinWaitlistHandler
{
    private readonly IWaitlistRepository _waitlist;
    private readonly IBookingRepository _bookings;
    private readonly TimeProvider _clock;
    private readonly ISlotHidingGate? _hidingGate;

    public JoinWaitlistHandler(IWaitlistRepository waitlist, IBookingRepository bookings, TimeProvider? clock = null, ISlotHidingGate? hidingGate = null)
    {
        _waitlist = waitlist;
        _bookings = bookings;
        _clock = clock ?? TimeProvider.System;
        _hidingGate = hidingGate;
    }

    // #8654 — the duplicate check, the position read and the insert must not be separable by another joiner:
    // the same slot capacity lock CreateBookingHandler takes (#6178), so two joins of one slot are serialised.
    public async Task<WaitlistDto> HandleAsync(JoinWaitlistCommand command, CancellationToken cancellationToken)
    {
        // #10012, DEC-139 — a class of a person hidden everywhere is not there to be booked; the lists leave it out and so does the write.
        if (_hidingGate is not null && await _hidingGate.IsHiddenAsync(command.SlotId, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.Booking.SlotNotFound);

        return await _bookings.ExecuteUnderSlotCapacityLockAsync(command.SlotId, ct => JoinAsync(command, ct), cancellationToken).ConfigureAwait(false);
    }

    private async Task<WaitlistDto> JoinAsync(JoinWaitlistCommand command, CancellationToken cancellationToken)
    {
        var confirmedCount = await _bookings
            .CountConfirmedForSlotAsync(command.TenantId, command.SlotId, cancellationToken)
            .ConfigureAwait(false);

        var slotAtCapacity = confirmedCount >= command.SlotCapacity;

        var hasActiveBooking = await _bookings
            .HasActiveBookingForSlotAsync(command.TenantId, command.Subject, command.SlotId, cancellationToken)
            .ConfigureAwait(false);

        var duplicate = await _waitlist
            .FindQueuedAsync(command.TenantId, command.Subject, command.SlotId, cancellationToken)
            .ConfigureAwait(false);

        var nextPosition = await _waitlist
            .GetNextPositionAsync(command.TenantId, command.SlotId, cancellationToken)
            .ConfigureAwait(false);

        var entry = WaitlistEntry.Join(
            command.TenantId, command.Subject, command.SlotId, command.BookerIsSlotInstructor,
            slotAtCapacity, duplicate is not null, command.SlotStatusIsBookingOpen, nextPosition,
            command.SlotStartUtc, _clock.GetUtcNow(), hasActiveBooking, command.TenantBookingClosed, command.BookerEmailNotConfirmed, command.BookerPhoneNotConfirmed,
            command.BookerHasVerifiedPhone, command.SlotIsIndividual);

        await _waitlist.AddAsync(entry, cancellationToken).ConfigureAwait(false);
        await _waitlist.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return WaitlistDto.From(entry);
    }
}
