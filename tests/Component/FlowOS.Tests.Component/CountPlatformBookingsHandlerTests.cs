// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Application.Queries;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>#7553 / D34-O2 — a platform-wide count: it asks for NO tenant, and returns a number, not rows.</summary>
public sealed class CountPlatformBookingsHandlerTests
{
    private static readonly DateTimeOffset Anchor = new(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task CountsTheRowsOfTheWindow_AcrossAllTenants()
    {
        var bookings = Substitute.For<IBookingRepository>();
        bookings.GetAttributionRowsAsync(null, Anchor.AddDays(-7), Anchor, Arg.Any<CancellationToken>())
            .Returns([new BookingAttributionRow(Anchor.AddDays(-1), null), new BookingAttributionRow(Anchor.AddDays(-2), null)]);

        var count = await new CountPlatformBookingsHandler(bookings)
            .HandleAsync(new CountPlatformBookingsQuery(Anchor.AddDays(-7), Anchor), CancellationToken.None);

        Assert.Equal(2, count);
    }

    [Fact]
    public async Task NoBookings_IsAKnownZero()
    {
        var bookings = Substitute.For<IBookingRepository>();
        bookings.GetAttributionRowsAsync(null, default, default, default).ReturnsForAnyArgs([]);

        var count = await new CountPlatformBookingsHandler(bookings)
            .HandleAsync(new CountPlatformBookingsQuery(Anchor.AddDays(-7), Anchor), CancellationToken.None);

        Assert.Equal(0, count);
    }
}
