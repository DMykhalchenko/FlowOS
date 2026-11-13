// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Domain;

// DEC-405 / #10302 — the outcome the person cancelling a class chose for a paid booking rides on BookingCancelled.
public sealed class BookingClassCancelOutcomeTests
{
    private static readonly DateTimeOffset Now = new(2099, 1, 1, 9, 0, 0, TimeSpan.Zero);

    private static BookingAggregate Confirmed()
    {
        var booking = BookingAggregate.Create(
            TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: Now.AddHours(5), nowUtc: Now.AddDays(-2));
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);
        booking.ClearDomainEvents();
        return booking;
    }

    [Fact]
    public void WithNoChoice_TheEventCarriesNone_WhichMeansARefund()
    {
        var booking = Confirmed();

        booking.CancelBecauseClassCancelled(Now);

        Assert.Null(Assert.Single(booking.DomainEvents.OfType<BookingCancelled>()).ClassCancelOutcome);
    }

    [Theory]
    [InlineData(ClassCancelOutcome.Refund)]
    [InlineData(ClassCancelOutcome.OneClassMembership)]
    [InlineData(ClassCancelOutcome.Move)]
    public void AChosenOutcome_IsCarriedByTheCancellationEvent(ClassCancelOutcome outcome)
    {
        var booking = Confirmed();
        booking.ChooseClassCancelOutcome(outcome);

        booking.CancelBecauseClassCancelled(Now);

        Assert.Equal(outcome, Assert.Single(booking.DomainEvents.OfType<BookingCancelled>()).ClassCancelOutcome);
    }

    [Fact]
    public void AChoiceAfterTheBookingIsCancelled_IsRefused()
    {
        var booking = Confirmed();
        booking.CancelBecauseClassCancelled(Now);

        var error = Assert.Throws<InvalidOperationException>(() => booking.ChooseClassCancelOutcome(ClassCancelOutcome.Move));

        Assert.Equal("booking.class_cancel_outcome_after_cancellation", error.Message);
    }

    [Fact]
    public void ARepeatedCancellation_RaisesNoSecondEvent()
    {
        var booking = Confirmed();
        booking.ChooseClassCancelOutcome(ClassCancelOutcome.OneClassMembership);
        booking.CancelBecauseClassCancelled(Now);

        booking.CancelBecauseClassCancelled(Now.AddMinutes(1));

        Assert.Single(booking.DomainEvents.OfType<BookingCancelled>());
    }

    [Fact]
    public void ABookingOfAPlatformActor_CanOnlyBeRefunded()
    {
        var booking = BookingAggregate.CreateForVenuelessEvent(
            FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New(), SlotId.New(), bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: Now.AddHours(5), nowUtc: Now.AddDays(-2));

        booking.ChooseClassCancelOutcome(ClassCancelOutcome.Refund);
        var error = Assert.Throws<InvalidOperationException>(() => booking.ChooseClassCancelOutcome(ClassCancelOutcome.OneClassMembership));

        Assert.Equal("booking.class_cancel_outcome_needs_client", error.Message);
    }
}
