// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Web.Platform;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// #9981 (b), D52-V3 — the «За джерелами» table: four Monday-aligned weeks of new bookings by first-touch channel, sums only; a channel with fewer than 3 in the window is folded into «Інше».
public sealed class FirstTouchSourcesTests
{
    private static readonly DateOnly Week1 = new(2026, 10, 12);

    private static FirstTouchWeek Week(int index, params (AttributionChannel Channel, int Count)[] counts) =>
        new(Week1.AddDays(7 * index), Enum.GetValues<AttributionChannel>().ToDictionary(c => c, c => counts.Where(x => x.Channel == c).Sum(x => x.Count)));

    [Fact]
    public void TheRowsAreTheChannelsWithBookings_BiggestFirst_EachWithItsFourWeeks()
    {
        var read = new[]
        {
            Week(0, (AttributionChannel.Organic, 2), (AttributionChannel.Direct, 5)),
            Week(1, (AttributionChannel.Organic, 3), (AttributionChannel.Direct, 1)),
            Week(3, (AttributionChannel.Organic, 4)),
        };

        var sources = FirstTouchSources.From(read, Week1);

        Assert.Equal(4, sources.Weeks.Count);
        Assert.Equal(Week1.AddDays(21), sources.Weeks[3]);
        Assert.Equal([AttributionChannel.Organic, AttributionChannel.Direct], sources.Rows.Select(r => r.Channel!.Value));
        Assert.Equal([2, 3, 0, 4], sources.Rows[0].Weekly);
        Assert.Equal(9, sources.Rows[0].Total);
        Assert.Equal([5, 1, 0, 0], sources.Rows[1].Weekly);
        Assert.Equal(15, sources.Total);
    }

    [Fact]
    public void AChannelWithFewerThanThreeBookings_IsFoldedIntoOther_NeverShownOnItsOwn()
    {
        var read = new[]
        {
            Week(0, (AttributionChannel.Organic, 4), (AttributionChannel.Maps, 1), (AttributionChannel.Qr, 1)),
            Week(2, (AttributionChannel.Maps, 1)),
        };

        var sources = FirstTouchSources.From(read, Week1);

        // Maps is 2 over the window and Qr is 1: both are small, so neither has a row and «Інше» holds their sum per week.
        Assert.Equal([AttributionChannel.Organic, null], sources.Rows.Select(r => r.Channel));
        var other = sources.Rows[^1];
        Assert.Null(other.Channel);
        Assert.Equal([2, 0, 1, 0], other.Weekly);
        Assert.DoesNotContain(sources.Rows, r => r.Channel is AttributionChannel.Maps or AttributionChannel.Qr);
    }

    [Fact]
    public void ExactlyThreeStaysARow_AndNoBookingsIsNoRow()
    {
        var sources = FirstTouchSources.From([Week(0, (AttributionChannel.Social, 3))], Week1);

        var row = Assert.Single(sources.Rows);
        Assert.Equal(AttributionChannel.Social, row.Channel);
        Assert.Empty(FirstTouchSources.From([], Week1).Rows);
        Assert.Equal(0, FirstTouchSources.From([], Week1).Total);
    }

    [Fact]
    public void AWeekOutsideTheFourIsNotCounted()
    {
        var outside = new FirstTouchWeek(Week1.AddDays(-7), Enum.GetValues<AttributionChannel>().ToDictionary(c => c, c => c == AttributionChannel.Organic ? 9 : 0));

        var sources = FirstTouchSources.From([outside, Week(0, (AttributionChannel.Organic, 3))], Week1);

        Assert.Equal(3, Assert.Single(sources.Rows).Total);
    }

    // The window every reader shares: four Monday-aligned weeks ending with the current one; a Monday is its own week, a Sunday still belongs to the week that began six days before.
    [Theory]
    [InlineData("2026-11-09T00:00:00Z", "2026-10-19")]
    [InlineData("2026-11-10T13:45:00Z", "2026-10-19")]
    [InlineData("2026-11-15T23:59:00Z", "2026-10-19")]
    [InlineData("2026-11-16T00:00:00Z", "2026-10-26")]
    public void TheWindowIsTheFourMondaysEndingWithTheCurrentWeek(string now, string firstWeek)
    {
        var (first, from) = FirstTouchSources.WindowAt(DateTimeOffset.Parse(now, System.Globalization.CultureInfo.InvariantCulture));

        Assert.Equal(DateOnly.Parse(firstWeek, System.Globalization.CultureInfo.InvariantCulture), first);
        Assert.Equal(new DateTimeOffset(first.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero), from);
        Assert.Equal(DayOfWeek.Monday, first.DayOfWeek);
    }
}
