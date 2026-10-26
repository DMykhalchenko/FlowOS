// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Attendance;
using Xunit;

namespace FlowOS.Tests.Component;

// #7328 — the one rule that decides which booking is a walk-in's: the CRM client, and nothing else.
public sealed class WalkInBookingMatchTests
{
    [Fact]
    public void TheBookingOfTheSameClient_IsFound()
    {
        var client = Guid.NewGuid();
        var booking = Guid.NewGuid();

        var found = WalkInBookingMatch.BookingIdFor([new ConfirmedSlotBooking(Guid.NewGuid(), Guid.NewGuid()), new ConfirmedSlotBooking(booking, client)], client);

        Assert.Equal(booking, found);
    }

    [Fact]
    public void ANeighboursBooking_IsNotTheirs()
    {
        Assert.Null(WalkInBookingMatch.BookingIdFor([new ConfirmedSlotBooking(Guid.NewGuid(), Guid.NewGuid())], Guid.NewGuid()));
    }

    [Fact]
    public void AClientThatCannotBeResolved_MatchesNothing_NotTheFirstBooking()
    {
        Assert.Null(WalkInBookingMatch.BookingIdFor([new ConfirmedSlotBooking(Guid.NewGuid(), Guid.NewGuid())], personId: null));
    }

    [Fact]
    public void NoBookings_MatchNothing()
    {
        Assert.Null(WalkInBookingMatch.BookingIdFor([], Guid.NewGuid()));
    }

    // #7480 — the key is the id the booking is held by: for a practitioner's class in a rented hall that is the actor.
    [Fact]
    public void TheRentedHallBookingOfTheSameActor_IsFound()
    {
        var actor = Guid.NewGuid();
        var booking = Guid.NewGuid();

        Assert.Equal(booking, WalkInBookingMatch.BookingIdFor([new ConfirmedSlotBooking(booking, actor)], actor));
    }
}
