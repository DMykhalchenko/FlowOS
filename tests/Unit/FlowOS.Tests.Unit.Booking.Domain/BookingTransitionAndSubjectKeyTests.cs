using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Domain;

// Audit #8609, Stage 4 — rows of the Booking traceability matrix that were enforced but asserted nowhere:
// M13 (a cancelled booking is terminal), M28 (a cancelled class cancels its bookings, once), M22 (the DEC-119
// accessors answer a booking of the other subject kind with their own key, not just "some exception").
public class BookingTransitionAndSubjectKeyTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 11, 2, 9, 0, 0, TimeSpan.Zero);

    private static BookingAggregate ConfirmedBooking()
    {
        var booking = BookingAggregate.Create(
            Tenant, ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: Now.AddDays(1), nowUtc: Now);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, nowUtc: Now);
        return booking;
    }

    private static BookingAggregate VenuelessBooking() =>
        BookingAggregate.CreateForVenuelessEvent(
            PlatformActorId.New(), SlotId.New(), bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: Now.AddDays(1), nowUtc: Now);

    [Fact]
    public void Confirm_OnACancelledBooking_ThrowsInvalidTransition()
    {
        var booking = ConfirmedBooking();
        booking.CancelBecauseClassCancelled(Now);

        var ex = Assert.Throws<InvalidOperationException>(
            () => booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, nowUtc: Now));

        Assert.Equal("booking.invalid_transition", ex.Message);
        Assert.Equal(BookingStatus.Cancelled, booking.Status);
    }

    [Fact]
    public void Confirm_OnAConfirmedBooking_IsRefused_AndKeepsTheFirstStampAndRaisesNoSecondEvent()
    {
        var booking = ConfirmedBooking();
        var confirmedAt = booking.ConfirmedAtUtc;
        var events = booking.DomainEvents.Count;

        var ex = Assert.Throws<InvalidOperationException>(
            () => booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, nowUtc: Now.AddHours(1)));

        Assert.Equal("booking.invalid_transition", ex.Message);
        Assert.Equal(confirmedAt, booking.ConfirmedAtUtc);
        Assert.Equal(events, booking.DomainEvents.Count);
    }

    [Fact]
    public void CancelBecauseClassCancelled_CancelsWithItsReason_AndRaisesOneEvent()
    {
        var booking = ConfirmedBooking();

        booking.CancelBecauseClassCancelled(Now);

        var cancelled = Assert.Single(booking.DomainEvents.OfType<BookingCancelled>());
        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        Assert.Equal(Now, booking.CancelledAtUtc);
        Assert.Equal(BookingCancellationReasons.ClassCancelled, booking.CancellationReasonCode);
        Assert.Equal(BookingCancellationReasons.ClassCancelled, cancelled.ReasonCode);
        Assert.Equal(booking.Id, cancelled.BookingId);
        Assert.Equal(booking.SlotId, cancelled.SlotId);
    }

    [Fact]
    public void CancelBecauseClassCancelled_Twice_KeepsTheFirstCancellationAndRaisesNothingNew()
    {
        var booking = ConfirmedBooking();
        booking.CancelBecauseClassCancelled(Now);

        booking.CancelBecauseClassCancelled(Now.AddMinutes(10));

        Assert.Single(booking.DomainEvents.OfType<BookingCancelled>());
        Assert.Equal(Now, booking.CancelledAtUtc);
    }

    [Fact]
    public void ForAVenuelessBooking_TheTenantAccessorNamesItsOwnKey()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => VenuelessBooking().TenantId);

        Assert.Equal("booking.tenant_id_not_applicable_for_platform_subject", ex.Message);
    }

    [Fact]
    public void ForAVenuelessBooking_TheClientAccessorNamesItsOwnKey()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => VenuelessBooking().ClientId);

        Assert.Equal("booking.client_id_not_applicable_for_platform_subject", ex.Message);
    }

    [Fact]
    public void ForAClientSubject_AsPlatformActorIdNamesItsOwnKey()
    {
        var subject = ConfirmedBooking().Subject;

        var ex = Assert.Throws<InvalidOperationException>(() => subject.AsPlatformActorId());

        Assert.Equal("booking.platform_actor_id_not_applicable_for_client_subject", ex.Message);
    }
}
