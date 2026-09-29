using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Application;

// #6591 — cancelling a class used to leave every booking on it Confirmed and tell nobody.
public sealed class CancelBookingsForCancelledSlotHandlerTests
{
    private static BookingAggregate VenuelessBooking(SlotId slot) =>
        BookingAggregate.CreateForVenuelessEvent(PlatformActorId.New(), slot,
            bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: DateTimeOffset.UtcNow.AddMinutes(20), nowUtc: DateTimeOffset.UtcNow);

    [Fact]
    public async Task EveryLiveBookingOnTheSlot_IsCancelled_EvenInsideTheCancellationWindow()
    {
        var repo = new FakeBookingRepository();
        var slot = SlotId.New();
        var first = VenuelessBooking(slot);
        var second = VenuelessBooking(slot);
        await repo.AddAsync(first, CancellationToken.None);
        await repo.AddAsync(second, CancellationToken.None);

        var cancelled = await new CancelBookingsForCancelledSlotHandler(repo)
            .HandleAsync(new CancelBookingsForCancelledSlotCommand(slot), CancellationToken.None);

        Assert.Equal(2, cancelled);
        Assert.All(new[] { first, second }, b =>
        {
            Assert.Equal(BookingStatus.Cancelled, b.Status);
            Assert.Equal(BookingCancellationReasons.ClassCancelled, b.CancellationReasonCode);
            Assert.Single(b.DomainEvents.OfType<BookingCancelled>());
        });
    }

    [Fact]
    public async Task ABookingOnAnotherSlot_IsLeftAlone()
    {
        var repo = new FakeBookingRepository();
        var other = VenuelessBooking(SlotId.New());
        await repo.AddAsync(other, CancellationToken.None);

        var cancelled = await new CancelBookingsForCancelledSlotHandler(repo)
            .HandleAsync(new CancelBookingsForCancelledSlotCommand(SlotId.New()), CancellationToken.None);

        Assert.Equal(0, cancelled);
        Assert.NotEqual(BookingStatus.Cancelled, other.Status);
    }

    // At-least-once outbox delivery: the second run must neither re-cancel nor raise a second event.
    [Fact]
    public async Task ARedelivery_CancelsNothingAndRaisesNoSecondEvent()
    {
        var repo = new FakeBookingRepository();
        var slot = SlotId.New();
        var booking = VenuelessBooking(slot);
        await repo.AddAsync(booking, CancellationToken.None);
        var handler = new CancelBookingsForCancelledSlotHandler(repo);
        var command = new CancelBookingsForCancelledSlotCommand(slot);

        await handler.HandleAsync(command, CancellationToken.None);
        var second = await handler.HandleAsync(command, CancellationToken.None);

        Assert.Equal(0, second);
        Assert.Single(booking.DomainEvents.OfType<BookingCancelled>());
    }
}
