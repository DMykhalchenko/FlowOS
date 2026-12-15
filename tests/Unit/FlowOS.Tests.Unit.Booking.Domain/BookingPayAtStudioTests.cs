// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Domain;

// #8370 — the person took a seat and chose to settle it at the studio. A fact about the choice, carried only by a held seat; a second call is not a second fact.
public sealed class BookingPayAtStudioTests
{
    private static readonly DateTimeOffset Now = new(2030, 6, 1, 8, 0, 0, TimeSpan.Zero);

    private static BookingAggregate Requested() =>
        BookingAggregate.CreateForVenuelessEvent(PlatformActorId.New(), SlotId.New(), bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: Now.AddHours(10), nowUtc: Now);

    [Fact]
    public void ABookingStartsWithNoChoice()
    {
        Assert.False(Requested().PayAtStudioChosen);
    }

    [Fact]
    public void AHeldSeat_CarriesTheChoice_AndAsecondCallChangesNothing()
    {
        var booking = Requested();
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);

        booking.ChoosePayAtStudio();
        booking.ChoosePayAtStudio();

        Assert.True(booking.PayAtStudioChosen);
    }

    [Fact]
    public void ARequestedSeat_HoldsNothingToSettle_SoItTakesNoChoice()
    {
        var booking = Requested();

        booking.ChoosePayAtStudio();

        Assert.False(booking.PayAtStudioChosen);
    }
}
