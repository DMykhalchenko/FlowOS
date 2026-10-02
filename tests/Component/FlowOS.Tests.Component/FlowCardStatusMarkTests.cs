// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// #6845 — the status mark above the time, and the bookings row's person-focus shape. One shared FlowCard
// change for every cell that sets IEventFeedItem.StatusSuffix (owner ruling 2026-10-02).
public sealed class FlowCardStatusMarkTests : FlowOSTestContext
{
    private static BookingFeedItem Row(string status, string label, string client = "Дарія Коваль") =>
        new(new TenantBookingView(
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), client, "Ранкова Hatha",
                DateTimeOffset.UtcNow.AddDays(2), status, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(2).AddHours(1)),
            client, "Ранкова Hatha", StatusLabel: label);

    [Fact]
    public void TheStatusMark_PrecedesTheTime_InTheRightColumn()
    {
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, Row("Confirmed", "Підтверджено")));

        var right = cut.Find(".fc-right");
        var status = right.QuerySelector(".fc-status-label")!;
        var time = right.QuerySelector(".fc-rtime")!;

        Assert.Equal("Підтверджено", status.TextContent.Trim());
        Assert.True(status.CompareDocumentPosition(time).HasFlag(AngleSharp.Dom.DocumentPositions.Following),
            "the status mark must come before the time");
    }

    [Theory]
    [InlineData("Confirmed", "fc-status-label--positive")]
    [InlineData("Cancelled", "fc-status-label--warning")]
    public void TheStatusInk_FollowsTheTone(string status, string expectedClass)
    {
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, Row(status, "x")));

        Assert.Contains(expectedClass, cut.Find(".fc-status-label").ClassList);
    }

    [Fact]
    public void ARequestedBooking_KeepsTheNeutralInk()
    {
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, Row("Requested", "Запитано")));

        var classes = cut.Find(".fc-status-label").ClassList;
        Assert.DoesNotContain("fc-status-label--positive", classes);
        Assert.DoesNotContain("fc-status-label--warning", classes);
    }

    // Person-focus: the EVENT is the small eyebrow, the CLIENT the large essence line, and the avatar letter
    // names the client (the entity), never the class title nor a status word.
    [Fact]
    public void TheBookingRow_PutsTheClientOnTheMainLine_AndTheEventAbove()
    {
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, Row("Cancelled", "Скасовано", "Олена Бондар")));

        Assert.Equal("Олена Бондар", cut.Find(".fc-title").TextContent.Trim());
        Assert.Equal("Ранкова Hatha", cut.Find(".fc-studio").TextContent.Trim());
        Assert.Equal("О", cut.Find(".fc-avatar").TextContent.Trim()[..1]);
    }
}
