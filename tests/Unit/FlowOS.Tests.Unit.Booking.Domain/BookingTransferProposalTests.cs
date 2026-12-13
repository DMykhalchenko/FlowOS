// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Booking.Domain;

// D52-X69 (#12188): the space proposes to move a booked person to another class; the seat is held in the new class, and the person answers.
public sealed class BookingTransferProposalTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset OriginalStart = Now.AddDays(3);
    private static readonly DateTimeOffset NewStart = Now.AddDays(6);

    private static Modules.Booking.Domain.Entities.Booking Propose(
        PlatformActorId? host = null, PlatformActorId? answer = null, BookingSubject? subject = null, DateTimeOffset? originalStart = null,
        bool open = true, bool answerIsInstructor = false, DateTimeOffset? newStart = null, BookingId? from = null)
    {
        var answerActor = answer ?? PlatformActorId.New();
        return Modules.Booking.Domain.Entities.Booking.ProposeTransfer(
            host ?? PlatformActorId.New(), answerActor, subject ?? BookingSubject.OfActor(answerActor), from ?? BookingId.New(), originalStart ?? OriginalStart,
            tenantOfPlace: null, SlotId.New(), answerIsInstructor, open, newStart ?? NewStart, Now);
    }

    private static Modules.Booking.Domain.Entities.Booking ConfirmedOriginal(bool trial = false, bool discounted = false, Guid? membershipId = null)
    {
        var original = Modules.Booking.Domain.Entities.Booking.Create(
            FlowOS.BuildingBlocks.Domain.Tenancy.TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            OriginalStart, Now, membershipId: membershipId, trialRequested: trial, trialIsDiscounted: discounted, slotIsRegularClass: true);
        original.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);
        return original;
    }

    private static (Modules.Booking.Domain.Entities.Booking Original, Modules.Booking.Domain.Entities.Booking Proposal) ProposeFrom(Modules.Booking.Domain.Entities.Booking original) =>
        (original, Propose(from: original.Id));

    private static Modules.Booking.Domain.Entities.Booking ProposeWith(string? message)
    {
        var answer = PlatformActorId.New();
        return Modules.Booking.Domain.Entities.Booking.ProposeTransfer(
            PlatformActorId.New(), answer, BookingSubject.OfActor(answer), BookingId.New(), OriginalStart, tenantOfPlace: null, SlotId.New(), false, true, NewStart, Now, message: message);
    }

    [Theory]
    [InlineData("  Заміна залу  ", "Заміна залу")]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void TheHostsMessageIsKeptTrimmed_AndAnEmptyOneIsNone(string? written, string? kept) =>
        Assert.Equal(kept, ProposeWith(written).TransferMessage);

    [Fact]
    public void AMessageOverTheLimitIsRefused()
    {
        var error = Assert.Throws<InvalidOperationException>(() => ProposeWith(new string('а', Modules.Booking.Domain.Entities.Booking.MaxTransferMessageLength + 1)));

        Assert.Equal("booking.transfer_message_too_long", error.Message);
    }

    [Fact]
    public void TheMessageIsGoneOnceAnswered_WithdrawnLapsedOrErased()
    {
        var declined = ProposeWith("текст");
        declined.DeclineTransferProposal(Now.AddHours(1));
        var withdrawn = ProposeWith("текст");
        withdrawn.WithdrawTransferProposal(Now.AddHours(1));
        var lapsed = ProposeWith("текст");
        Assert.True(lapsed.ExpireTransferProposal(OriginalStart));
        var erased = ProposeWith("текст");
        Assert.True(erased.HoldsPersonalText);
        erased.ErasePersonalNote();

        Assert.All([declined, withdrawn, lapsed, erased], p => Assert.Null(p.TransferMessage));
    }

    [Fact]
    public void AProposalIsARequestedHeldSeat_DueTwoHoursBeforeTheOriginalClass_AndRaisesOnlyBookingTransferProposed()
    {
        var host = PlatformActorId.New();
        var answer = PlatformActorId.New();
        var booking = Propose(host, answer);

        Assert.Equal(BookingStatus.Requested, booking.Status);
        Assert.True(booking.IsOpenTransferProposal);
        Assert.Equal(host.Value, booking.InvitedByActorId);
        Assert.Equal(answer.Value, booking.TransferAnswerActorId);
        Assert.Equal(OriginalStart.AddHours(-2), booking.InviteExpiresAtUtc);
        Assert.IsType<BookingTransferProposed>(Assert.Single(booking.DomainEvents));
    }

    [Fact]
    public void AProposalIsNeverRaisedAsAnInvitation()
    {
        var booking = Propose();

        Assert.DoesNotContain(booking.DomainEvents, e => e is BookingInvited);
    }

    [Fact]
    public void WithLessThanTwoHoursToTheOriginalClass_NothingIsProposed()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Propose(originalStart: Now.AddHours(2)));

        Assert.Equal("booking.transfer_too_late", ex.Message);
    }

    [Fact]
    public void JustOverTwoHoursToTheOriginalClass_ItIsProposed()
    {
        var booking = Propose(originalStart: Now.AddHours(2).AddMinutes(1));

        Assert.True(booking.IsOpenTransferProposal);
    }

    [Fact]
    public void AnInstructorOfTheNewClassIsNeverProposedIt()
    {
        Assert.Throws<InvalidOperationException>(() => Propose(answerIsInstructor: true));
    }

    [Fact]
    public void ANewClassThatIsNotOpenOrHasBegun_CannotBeProposed()
    {
        Assert.Equal("booking.slot_not_open_for_booking", Assert.Throws<InvalidOperationException>(() => Propose(open: false)).Message);
        Assert.Equal("booking.class_already_started", Assert.Throws<InvalidOperationException>(() => Propose(newStart: Now)).Message);
    }

    [Fact]
    public void ThePersonAgreeing_ConfirmsTheSeat_AndRaisesBookingConfirmed()
    {
        var (original, booking) = ProposeFrom(ConfirmedOriginal());
        booking.ClearDomainEvents();

        booking.AcceptTransferProposal(original, remainingCapacity: 1, Now.AddHours(1));

        Assert.Equal(BookingStatus.Confirmed, booking.Status);
        Assert.Contains(booking.DomainEvents, e => e is BookingConfirmed);
    }

    // D52-X70 (#12332) — a move the space proposed is not the person's doing: the new booking keeps its own deadline, whatever the booking it replaces had missed.
    [Fact]
    public void AcceptingAProposal_DoesNotInheritAMissedDeadline()
    {
        var original = Modules.Booking.Domain.Entities.Booking.Create(
            FlowOS.BuildingBlocks.Domain.Tenancy.TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            OriginalStart, Now, movedAfterCancellationDeadline: true);
        original.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);
        var (_, booking) = ProposeFrom(original);

        booking.AcceptTransferProposal(original, remainingCapacity: 1, Now.AddHours(1));

        Assert.True(original.MovedAfterCancellationDeadline);
        Assert.False(booking.MovedAfterCancellationDeadline);
    }

    [Fact]
    public void AnAnswerAfterTheDeadline_IsRefused()
    {
        var (original, booking) = ProposeFrom(ConfirmedOriginal());

        var ex = Assert.Throws<InvalidOperationException>(() => booking.AcceptTransferProposal(original, 1, OriginalStart.AddHours(-2)));

        Assert.Equal("booking.transfer_expired", ex.Message);
        Assert.Equal(BookingStatus.Requested, booking.Status);
    }

    [Fact]
    public void Declining_FreesTheSeat_WithTheTransferReason_AndRaisesOnlyBookingTransferDeclined()
    {
        var booking = Propose();
        booking.ClearDomainEvents();

        booking.DeclineTransferProposal(Now.AddHours(1));

        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        Assert.Equal("transfer_declined", booking.CancellationReasonCode);
        Assert.IsType<BookingTransferDeclined>(Assert.Single(booking.DomainEvents));
    }

    [Fact]
    public void Withdrawing_FreesTheSeat_AndRaisesOnlyBookingTransferWithdrawn()
    {
        var booking = Propose();
        booking.ClearDomainEvents();

        booking.WithdrawTransferProposal(Now.AddHours(1));

        Assert.Equal("transfer_withdrawn", booking.CancellationReasonCode);
        Assert.IsType<BookingTransferWithdrawn>(Assert.Single(booking.DomainEvents));
    }

    [Fact]
    public void TheSweep_LapsesAProposalOnlyOnceItsDeadlineHasPassed_AndTwiceIsANoOp()
    {
        var booking = Propose();
        booking.ClearDomainEvents();

        Assert.False(booking.ExpireTransferProposal(OriginalStart.AddHours(-3)));
        Assert.True(booking.ExpireTransferProposal(OriginalStart.AddHours(-2)));
        Assert.False(booking.ExpireTransferProposal(OriginalStart.AddHours(-1)));

        Assert.Equal("transfer_expired", booking.CancellationReasonCode);
        Assert.IsType<BookingTransferExpired>(Assert.Single(booking.DomainEvents));
    }

    [Fact]
    public void AnAnsweredProposal_CannotBeAnsweredAgain()
    {
        var (original, booking) = ProposeFrom(ConfirmedOriginal());
        booking.DeclineTransferProposal(Now.AddHours(1));

        Assert.Equal("booking.invalid_transition", Assert.Throws<InvalidOperationException>(() => booking.AcceptTransferProposal(original, 1, Now.AddHours(2))).Message);
        Assert.Equal("booking.invalid_transition", Assert.Throws<InvalidOperationException>(() => booking.WithdrawTransferProposal(Now.AddHours(2))).Message);
    }

    [Fact]
    public void TheInvitationTransitions_NeverActOnAProposal()
    {
        var booking = Propose();

        Assert.Equal("booking.invalid_transition", Assert.Throws<InvalidOperationException>(() => booking.AcceptInvitation(1, Now.AddHours(1))).Message);
        Assert.Equal("booking.invalid_transition", Assert.Throws<InvalidOperationException>(() => booking.DeclineInvitation(Now.AddHours(1))).Message);
        Assert.Equal("booking.invalid_transition", Assert.Throws<InvalidOperationException>(() => booking.WithdrawInvitation(Now.AddHours(1))).Message);
        Assert.False(booking.ExpireInvitation(OriginalStart));
        Assert.True(booking.IsOpenTransferProposal);
    }

    [Fact]
    public void AProposalForAClientSubject_KeepsTheClientAsTheBookingsSubject_AndNamesTheAccountThatAnswers()
    {
        var client = BookingSubject.OfClient(ClientId.New());
        var answer = PlatformActorId.New();

        var booking = Modules.Booking.Domain.Entities.Booking.ProposeTransfer(
            PlatformActorId.New(), answer, client, BookingId.New(), OriginalStart, FlowOS.BuildingBlocks.Domain.Tenancy.TenantId.New(), SlotId.New(), false, true, NewStart, Now);

        Assert.Equal(client, booking.Subject);
        Assert.Equal(answer.Value, booking.TransferAnswerActorId);
    }

    [Fact]
    public void Agreeing_KeepsTheMembershipTheTrialAndTheArrivalOfTheOriginalBooking()
    {
        var membership = Guid.NewGuid();
        var (original, booking) = ProposeFrom(ConfirmedOriginal(trial: true, discounted: true, membershipId: membership));
        booking.ClearDomainEvents();

        booking.AcceptTransferProposal(original, 1, Now.AddHours(1));

        Assert.Equal(membership, booking.MembershipId);
        Assert.True(booking.IsTrial);
        Assert.True(booking.IsDiscountedTrial);
        Assert.Equal(original.Id.Value, booking.RescheduledFromBookingId);
        Assert.DoesNotContain(booking.DomainEvents, e => e is TrialClassClaimed);
    }

    [Fact]
    public void Agreeing_ForAPlainBooking_LeavesThePlainBookingPlain()
    {
        var (original, booking) = ProposeFrom(ConfirmedOriginal());

        booking.AcceptTransferProposal(original, 1, Now.AddHours(1));

        Assert.Null(booking.MembershipId);
        Assert.False(booking.IsTrial);
    }

    [Fact]
    public void Agreeing_NeedsTheBookingBeingMoved_StillConfirmed()
    {
        var original = ConfirmedOriginal();
        var other = ConfirmedOriginal();
        var booking = Propose(from: original.Id);

        Assert.Equal("booking.transfer_requires_confirmed_booking", Assert.Throws<InvalidOperationException>(() => booking.AcceptTransferProposal(other, 1, Now.AddHours(1))).Message);
        original.Cancel(Now, OriginalStart, TimeSpan.Zero, "client_request");
        Assert.Equal("booking.transfer_requires_confirmed_booking", Assert.Throws<InvalidOperationException>(() => booking.AcceptTransferProposal(original, 1, Now.AddHours(1))).Message);
    }
}
