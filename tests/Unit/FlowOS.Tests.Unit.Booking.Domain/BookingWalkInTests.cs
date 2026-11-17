// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Domain;

public sealed class BookingWalkInTests
{
    private static readonly DateTimeOffset Now = new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero);

    private static BookingAggregate WalkIn(bool suspended = false, bool instructor = false, bool open = true)
        => BookingAggregate.CreateForWalkIn(TenantId.New(), ClientId.New(), SlotId.New(), suspended, instructor, open, Now);

    [Fact]
    public void CreateForWalkIn_DoesNotAskWhetherTheClassHasStarted()
    {
        var booking = WalkIn();
        booking.Confirm(remainingCapacity: 1, duplicateActiveBooking: false, Now);

        Assert.Equal(BookingStatus.Confirmed, booking.Status);
    }

    [Fact]
    public void CreateForWalkIn_WhenTenantSuspended_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => WalkIn(suspended: true));

        Assert.Equal("tenant.suspended", ex.Message);
    }

    [Fact]
    public void CreateForWalkIn_WhenSlotNotOpenForBooking_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => WalkIn(open: false));

        Assert.Equal("booking.slot_not_open_for_booking", ex.Message);
    }

    [Fact]
    public void CreateForWalkIn_WhenBookerIsTheSlotInstructor_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => WalkIn(instructor: true));
    }

    [Fact]
    public void CreateForWalkIn_WhenClassIsFull_ConfirmRefusesWithTheTypedError()
    {
        var booking = WalkIn();

        var ex = Assert.Throws<InvalidOperationException>(() => booking.Confirm(remainingCapacity: 0, duplicateActiveBooking: false, Now));

        Assert.Equal("booking.class_is_full", ex.Message);
    }

    [Fact]
    public void CreateForWalkIn_IsNeverATrialBooking()
    {
        Assert.False(WalkIn().IsTrial);
    }

    [Fact]
    public void CancelBecauseWalkInAdmissionFailed_StillCancels_WithItsOwnReason()
    {
        var booking = WalkIn();
        booking.Confirm(1, false, Now);
        booking.ClearDomainEvents();

        booking.CancelBecauseWalkInAdmissionFailed(Now);

        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        var cancelled = Assert.Single(booking.DomainEvents.OfType<BookingCancelled>());
        Assert.Equal(BookingCancellationReasons.WalkInAdmissionFailed, cancelled.ReasonCode);
    }

    [Fact]
    public void CancelBecauseWalkInAdmissionFailed_IsIdempotent()
    {
        var booking = WalkIn();
        booking.Confirm(1, false, Now);
        booking.CancelBecauseWalkInAdmissionFailed(Now);
        booking.ClearDomainEvents();

        booking.CancelBecauseWalkInAdmissionFailed(Now);

        Assert.Empty(booking.DomainEvents.OfType<BookingCancelled>());
    }

    [Fact]
    public void CancelBecauseWalkInAdmissionFailed_LongAfterTheConfirmation_IsRefused_SoItIsNotAWindowBypass()
    {
        var booking = WalkIn();
        booking.Confirm(1, false, Now);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            booking.CancelBecauseWalkInAdmissionFailed(Now + BookingAggregate.WalkInRollbackWindow + TimeSpan.FromMinutes(1)));

        Assert.Equal("booking.walk_in_rollback_not_allowed", ex.Message);
        Assert.Equal(BookingStatus.Confirmed, booking.Status);
    }

    [Fact]
    public void CreateForWalkIn_StatesItsSourceOnTheAggregateAndOnTheEvent()
    {
        var booking = WalkIn();

        Assert.Equal(BookingSource.WalkIn, booking.Source);
        Assert.Equal(BookingSource.WalkIn, Assert.Single(booking.DomainEvents.OfType<BookingCreated>()).Source);
    }

    [Fact]
    public void Create_IsSelfService_SoTheWalkInSourceIsNeverImpliedByDefault()
    {
        var booking = BookingAggregate.Create(
            TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: Now.AddHours(1), nowUtc: Now);

        Assert.Equal(BookingSource.SelfService, booking.Source);
        Assert.Equal(BookingSource.SelfService, Assert.Single(booking.DomainEvents.OfType<BookingCreated>()).Source);
    }

    [Fact]
    public void CancelBecauseWalkInAdmissionFailed_OnAnOrdinaryBookingConfirmedAMinuteAgo_IsRefused()
    {
        var booking = BookingAggregate.Create(
            TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: Now.AddHours(1), nowUtc: Now);
        booking.Confirm(1, false, Now);

        var ex = Assert.Throws<InvalidOperationException>(() => booking.CancelBecauseWalkInAdmissionFailed(Now));

        Assert.Equal("booking.walk_in_rollback_not_allowed", ex.Message);
        Assert.Equal(BookingStatus.Confirmed, booking.Status);
    }

    [Fact]
    public void CancelBecauseWalkInAdmissionFailed_OnABookingThatWasNeverConfirmed_IsRefused()
    {
        var booking = WalkIn();

        Assert.Throws<InvalidOperationException>(() => booking.CancelBecauseWalkInAdmissionFailed(Now));
    }

    [Fact]
    public void CancelBecauseWalkInLeftUnmarked_HoursAfterTheConfirmation_CancelsWithTheAdmissionReason()
    {
        var booking = WalkIn();
        booking.Confirm(1, false, Now);
        booking.ClearDomainEvents();

        booking.CancelBecauseWalkInLeftUnmarked(Now.AddHours(3));

        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        Assert.Equal(BookingCancellationReasons.WalkInAdmissionFailed, Assert.Single(booking.DomainEvents.OfType<BookingCancelled>()).ReasonCode);
    }

    [Fact]
    public void CancelBecauseWalkInLeftUnmarked_IsIdempotent()
    {
        var booking = WalkIn();
        booking.Confirm(1, false, Now);
        booking.CancelBecauseWalkInLeftUnmarked(Now.AddHours(1));
        booking.ClearDomainEvents();

        booking.CancelBecauseWalkInLeftUnmarked(Now.AddHours(2));

        Assert.Empty(booking.DomainEvents.OfType<BookingCancelled>());
    }

    [Fact]
    public void CancelBecauseWalkInLeftUnmarked_OnAnOrdinaryBooking_IsRefused()
    {
        var booking = BookingAggregate.Create(
            TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: Now.AddHours(1), nowUtc: Now);
        booking.Confirm(1, false, Now);

        var ex = Assert.Throws<InvalidOperationException>(() => booking.CancelBecauseWalkInLeftUnmarked(Now));

        Assert.Equal("booking.walk_in_rollback_not_allowed", ex.Message);
    }
}
