// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Modules.Booking.Application.Commands;

// DEC-394 (#9279) — a teacher's invitation of a student to the teacher's own class. The class's facts (its owner, capacity, start, whether it is open) belong to
// Scheduling, which Booking must not reference: the caller resolves them, as for every other booking command.
public sealed record BookingInvitationDto(Guid BookingId, Guid SlotId, DateTimeOffset ExpiresAtUtc);

// One seat of a class is taken by a confirmed booking OR held by an open invitation: capacity is counted over both, in the one place every invitation command shares.
internal static class InvitationSeats
{
    // #7370 — `hallOnly` is a hybrid class: its hall seats are the in-person confirmed bookings, plus the invitations held (an invitation takes the hall).
    internal static async Task<int> HeldAsync(IBookingRepository repository, SlotId slotId, DateTimeOffset nowUtc, CancellationToken ct, bool hallOnly = false)
    {
        var confirmed = hallOnly
            ? await repository.CountConfirmedInPersonForSlotsAsync([slotId], ct).ConfigureAwait(false)
            : await repository.CountConfirmedForSlotsAsync([slotId], ct).ConfigureAwait(false);
        var held = await repository.CountHeldInvitationsForSlotsAsync([slotId], nowUtc, ct).ConfigureAwait(false);
        return (confirmed.TryGetValue(slotId, out var c) ? c : 0) + (held.TryGetValue(slotId, out var h) ? h : 0);
    }
}

public sealed record InviteStudentToClassCommand(
    PlatformActorId TeacherActorId,
    PlatformActorId StudentActorId,
    TenantId? TenantOfPlace,
    SlotId SlotId,
    int SlotCapacity,
    bool SlotOwnerIsTeacher,
    bool StudentIsSlotInstructor,
    bool SlotStatusIsBookingOpen,
    DateTimeOffset SlotStartUtc,
    DateTimeOffset ExpiresAtUtc,
    // #7370 — the class's format (Scheduling's fact, reported by the caller): an online-only class's invitation attends Online, a hybrid one's the hall.
    ClassFormat SlotFormat = ClassFormat.InPerson);

public sealed class InviteStudentToClassHandler
{
    private readonly IBookingRepository _repository;
    private readonly TimeProvider _clock;

    public InviteStudentToClassHandler(IBookingRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<BookingInvitationDto> HandleAsync(InviteStudentToClassCommand command, CancellationToken cancellationToken)
    {
        return await _repository.ExecuteUnderSlotCapacityLockAsync(command.SlotId, async ct =>
        {
            // Any live booking of this person on this class — a confirmed one or an invitation already open — makes a second one a duplicate.
            if (await _repository.HasActiveBookingForSlotByActorAsync(command.StudentActorId, command.SlotId, ct).ConfigureAwait(false))
            {
                throw new InvalidOperationException("booking.duplicate_active_booking");
            }

            var now = _clock.GetUtcNow();
            if (command.SlotCapacity - await InvitationSeats.HeldAsync(_repository, command.SlotId, now, ct, command.SlotFormat == ClassFormat.Hybrid).ConfigureAwait(false) <= 0)
            {
                throw new InvalidOperationException("booking.class_is_full");
            }

            var invitation = BookingAggregate.InviteStudent(
                command.TeacherActorId, command.StudentActorId, command.TenantOfPlace, command.SlotId, command.SlotOwnerIsTeacher, command.StudentIsSlotInstructor,
                command.SlotStatusIsBookingOpen, command.SlotStartUtc, now, command.ExpiresAtUtc, command.SlotFormat);

            await _repository.AddAsync(invitation, ct).ConfigureAwait(false);
            await _repository.SaveChangesAsync(ct).ConfigureAwait(false);

            return new BookingInvitationDto(invitation.Id.Value, command.SlotId.Value, command.ExpiresAtUtc);
        }, cancellationToken).ConfigureAwait(false);
    }
}

// The student's «Прийняти». The invitation belongs to the person it names: anyone else's id reads as absent.
public sealed record AcceptBookingInvitationCommand(PlatformActorId StudentActorId, BookingId BookingId, int SlotCapacity, ClassFormat SlotFormat = ClassFormat.InPerson);

public sealed class AcceptBookingInvitationHandler
{
    private readonly IBookingRepository _repository;
    private readonly TimeProvider _clock;

    public AcceptBookingInvitationHandler(IBookingRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task HandleAsync(AcceptBookingInvitationCommand command, CancellationToken cancellationToken)
    {
        var invitation = await _repository.FindInvitationAsync(command.BookingId, cancellationToken).ConfigureAwait(false);
        if (invitation is null || invitation.Subject != BookingSubject.OfActor(command.StudentActorId))
        {
            throw new InvalidOperationException("booking.invitation_not_found");
        }

        await _repository.ExecuteUnderSlotCapacityLockAsync(invitation.SlotId, async ct =>
        {
            var now = _clock.GetUtcNow();
            // This invitation's own hold is not counted against it: it is the seat being taken.
            var otherHeld = await InvitationSeats.HeldAsync(_repository, invitation.SlotId, now, ct, command.SlotFormat == ClassFormat.Hybrid).ConfigureAwait(false) - (invitation.IsOpenInvitation && now < invitation.InviteExpiresAtUtc ? 1 : 0);
            invitation.AcceptInvitation(command.SlotCapacity - otherHeld, now);
            await _repository.SaveChangesAsync(ct).ConfigureAwait(false);
            return 0;
        }, cancellationToken).ConfigureAwait(false);
    }
}

public sealed record DeclineBookingInvitationCommand(PlatformActorId StudentActorId, BookingId BookingId);

public sealed class DeclineBookingInvitationHandler
{
    private readonly IBookingRepository _repository;
    private readonly TimeProvider _clock;

    public DeclineBookingInvitationHandler(IBookingRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task HandleAsync(DeclineBookingInvitationCommand command, CancellationToken cancellationToken)
    {
        var invitation = await _repository.FindInvitationAsync(command.BookingId, cancellationToken).ConfigureAwait(false);
        if (invitation is null || invitation.Subject != BookingSubject.OfActor(command.StudentActorId))
        {
            throw new InvalidOperationException("booking.invitation_not_found");
        }

        invitation.DeclineInvitation(_clock.GetUtcNow());
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

public sealed record WithdrawBookingInvitationCommand(PlatformActorId TeacherActorId, BookingId BookingId);

public sealed class WithdrawBookingInvitationHandler
{
    private readonly IBookingRepository _repository;
    private readonly TimeProvider _clock;

    public WithdrawBookingInvitationHandler(IBookingRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task HandleAsync(WithdrawBookingInvitationCommand command, CancellationToken cancellationToken)
    {
        var invitation = await _repository.FindInvitationAsync(command.BookingId, cancellationToken).ConfigureAwait(false);
        if (invitation is null || invitation.InvitedByActorId != command.TeacherActorId.Value)
        {
            throw new InvalidOperationException("booking.invitation_not_found");
        }

        invitation.WithdrawInvitation(_clock.GetUtcNow());
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

// The sweep: every open invitation whose deadline has passed lapses and its seat is free again. Returns how many lapsed.
public sealed record ExpireBookingInvitationsCommand(int Take = 200);

public sealed class ExpireBookingInvitationsHandler
{
    private readonly IBookingRepository _repository;
    private readonly TimeProvider _clock;

    public ExpireBookingInvitationsHandler(IBookingRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<int> HandleAsync(ExpireBookingInvitationsCommand command, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var due = await _repository.GetDueInvitationsAsync(now, command.Take, cancellationToken).ConfigureAwait(false);
        var lapsed = due.Count(held => held.IsTransferProposal ? held.ExpireTransferProposal(now) : held.ExpireInvitation(now));
        if (lapsed > 0)
        {
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return lapsed;
    }
}
