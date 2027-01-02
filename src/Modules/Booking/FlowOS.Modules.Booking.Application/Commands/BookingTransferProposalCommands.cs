// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Application.Seats;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Modules.Booking.Application.Commands;

// D52-X69 (#12188) — the space proposes to move a booked person to another class; the person answers. These handlers move the HELD SEAT only: the booking being
// moved is read, never changed, and the money (the difference, the credit) and the cancelling of the original belong to the step that follows the person's «Погодитись».
// The classes' own facts (capacity, start, whether open, whether the person leads it) belong to Scheduling, which Booking must not reference: the caller resolves them.
public sealed record BookingTransferProposalDto(Guid BookingId, Guid SlotId, DateTimeOffset ExpiresAtUtc);

public sealed record ProposeBookingTransferCommand(
    PlatformActorId HostActorId,
    PlatformActorId AnswerActorId,
    BookingId FromBookingId,
    DateTimeOffset OriginalSlotStartUtc,
    TenantId? TenantOfPlace,
    SlotId NewSlotId,
    int NewSlotCapacity,
    bool AnswerIsNewSlotInstructor,
    bool NewSlotStatusIsBookingOpen,
    DateTimeOffset NewSlotStartUtc,
    ClassFormat NewSlotFormat = ClassFormat.InPerson,
    string? Message = null);

public sealed class ProposeBookingTransferHandler
{
    private readonly IBookingRepository _repository;
    private readonly TimeProvider _clock;

    private readonly ISlotSeatRule? _seatRule;

    public ProposeBookingTransferHandler(IBookingRepository repository, TimeProvider? clock = null, ISlotSeatRule? seatRule = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
        _seatRule = seatRule;
    }

    public async Task<BookingTransferProposalDto> HandleAsync(ProposeBookingTransferCommand command, CancellationToken cancellationToken)
    {
        var original = (await _repository.GetByIdsAsync([command.FromBookingId], cancellationToken).ConfigureAwait(false)).FirstOrDefault()
            ?? throw new InvalidOperationException("booking.not_found");
        if (original.Status != BookingStatus.Confirmed || original.IsTransferProposal)
        {
            throw new InvalidOperationException("booking.transfer_requires_confirmed_booking");
        }

        if (original.SlotId == command.NewSlotId)
        {
            throw new InvalidOperationException("booking.transfer_same_class");
        }

        var seatFormat = await _seatRule.SeatFormatAsync(command.NewSlotId, command.NewSlotFormat, cancellationToken).ConfigureAwait(false);

        return await _repository.ExecuteUnderSlotCapacityLockAsync(command.NewSlotId, async ct =>
        {
            var now = _clock.GetUtcNow();
            if (await _repository.FindOpenTransferProposalForBookingAsync(command.FromBookingId, now, ct).ConfigureAwait(false) is not null)
            {
                throw new InvalidOperationException("booking.transfer_already_proposed");
            }

            var alreadyOnNewClass = original.Subject.Kind == BookingSubjectKind.Client
                ? await _repository.HasActiveBookingForSlotAsync(original.TenantId, original.Subject, command.NewSlotId, ct).ConfigureAwait(false)
                : await _repository.HasActiveBookingForSlotByActorAsync(original.Subject.AsPlatformActorId(), command.NewSlotId, ct).ConfigureAwait(false);
            if (alreadyOnNewClass)
            {
                throw new InvalidOperationException("booking.duplicate_active_booking");
            }

            if (command.NewSlotCapacity - await InvitationSeats.HeldAsync(_repository, command.NewSlotId, now, ct, seatFormat == ClassFormat.Hybrid).ConfigureAwait(false) <= 0)
            {
                throw new InvalidOperationException("booking.class_is_full");
            }

            var proposal = BookingAggregate.ProposeTransfer(
                command.HostActorId, command.AnswerActorId, original.Subject, command.FromBookingId, command.OriginalSlotStartUtc, command.TenantOfPlace, command.NewSlotId,
                command.AnswerIsNewSlotInstructor, command.NewSlotStatusIsBookingOpen, command.NewSlotStartUtc, now, command.NewSlotFormat, command.Message);

            await _repository.AddAsync(proposal, ct).ConfigureAwait(false);
            await _repository.SaveChangesAsync(ct).ConfigureAwait(false);

            return new BookingTransferProposalDto(proposal.Id.Value, command.NewSlotId.Value, proposal.InviteExpiresAtUtc!.Value);
        }, cancellationToken).ConfigureAwait(false);
    }
}

// The person's «Погодитись». The proposal belongs to the account it names: anyone else's id reads as absent.
public sealed record AcceptBookingTransferCommand(PlatformActorId AnswerActorId, BookingId ProposalId, int SlotCapacity, ClassFormat SlotFormat = ClassFormat.InPerson);

public sealed class AcceptBookingTransferHandler
{
    private readonly IBookingRepository _repository;
    private readonly TimeProvider _clock;

    private readonly ISlotSeatRule? _seatRule;

    public AcceptBookingTransferHandler(IBookingRepository repository, TimeProvider? clock = null, ISlotSeatRule? seatRule = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
        _seatRule = seatRule;
    }

    public async Task HandleAsync(AcceptBookingTransferCommand command, CancellationToken cancellationToken)
    {
        var proposal = await _repository.FindTransferProposalAsync(command.ProposalId, cancellationToken).ConfigureAwait(false);
        if (proposal is null || proposal.TransferAnswerActorId != command.AnswerActorId.Value)
        {
            throw new InvalidOperationException("booking.transfer_not_found");
        }

        var seatFormat = await _seatRule.SeatFormatAsync(proposal.SlotId, command.SlotFormat, cancellationToken).ConfigureAwait(false);

        await _repository.ExecuteUnderSlotCapacityLockAsync(proposal.SlotId, async ct =>
        {
            var now = _clock.GetUtcNow();
            // The proposal's own hold is not counted against it: it is the seat being taken.
            var otherHeld = await InvitationSeats.HeldAsync(_repository, proposal.SlotId, now, ct, seatFormat == ClassFormat.Hybrid).ConfigureAwait(false)
                - (proposal.IsOpenTransferProposal && now < proposal.InviteExpiresAtUtc ? 1 : 0);
            var original = (await _repository.GetByIdsAsync([new BookingId(proposal.TransferFromBookingId!.Value)], ct).ConfigureAwait(false)).FirstOrDefault()
                ?? throw new InvalidOperationException("booking.not_found");
            proposal.AcceptTransferProposal(original, command.SlotCapacity - otherHeld, now);
            await _repository.SaveChangesAsync(ct).ConfigureAwait(false);
            return 0;
        }, cancellationToken).ConfigureAwait(false);
    }
}

// «Залишити як є».
public sealed record DeclineBookingTransferCommand(PlatformActorId AnswerActorId, BookingId ProposalId);

public sealed class DeclineBookingTransferHandler
{
    private readonly IBookingRepository _repository;
    private readonly TimeProvider _clock;

    public DeclineBookingTransferHandler(IBookingRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task HandleAsync(DeclineBookingTransferCommand command, CancellationToken cancellationToken)
    {
        var proposal = await _repository.FindTransferProposalAsync(command.ProposalId, cancellationToken).ConfigureAwait(false);
        if (proposal is null || proposal.TransferAnswerActorId != command.AnswerActorId.Value)
        {
            throw new InvalidOperationException("booking.transfer_not_found");
        }

        proposal.DeclineTransferProposal(_clock.GetUtcNow());
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

// «Скасувати пропозицію»: only the host who proposed.
public sealed record WithdrawBookingTransferCommand(PlatformActorId HostActorId, BookingId ProposalId);

public sealed class WithdrawBookingTransferHandler
{
    private readonly IBookingRepository _repository;
    private readonly TimeProvider _clock;

    public WithdrawBookingTransferHandler(IBookingRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task HandleAsync(WithdrawBookingTransferCommand command, CancellationToken cancellationToken)
    {
        var proposal = await _repository.FindTransferProposalAsync(command.ProposalId, cancellationToken).ConfigureAwait(false);
        if (proposal is null || proposal.InvitedByActorId != command.HostActorId.Value)
        {
            throw new InvalidOperationException("booking.transfer_not_found");
        }

        proposal.WithdrawTransferProposal(_clock.GetUtcNow());
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
