using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace FlowOS.Tests.Component;

// #2481 — the day divider's RULE, which IS the change: a marker is derived from the data (the day changed)
// and from the window (longer than a week), never from a hand-kept list of "cells that get dates". A list
// would need maintaining and would drift; a rule cannot.
//
// So the rule is what gets tested — including the two places it must stay SILENT, because those are the
// ways a marker becomes furniture: a cell that is a week either way (Актуальне) and a cell with no time
// axis at all (a relationship feed, where a day marker would impose an axis the cell does not have).
public sealed class FeedDayMarkerTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 13, 12, 0, 0, TimeSpan.Zero);

    // The day a row falls on is the STUDIO's day, not the server's (#3058), so the rule takes the zone as
    // an argument. Midday UTC is the same date in Kyiv, so these cases read identically either way — the
    // point is that the frame is now stated rather than inherited from whatever host runs the test.
    private static readonly StudioTime Studio = new(new ConfigurationBuilder().Build());

    [Theory]
    // Windows long enough that dozens of rows share a date and the eye needs to see where a day ends.
    [InlineData(FeedRole.Payments, -90, 0, true)]     // «Оплати»    — 90 days back
    [InlineData(FeedRole.Clients, -365, 0, true)]     // «Клієнти»   — a year back
    [InlineData(FeedRole.Waitlist, -90, 90, true)]    // «Черга»
    [InlineData(FeedRole.Slots, -90, 90, true)]       // «Заняття»
    [InlineData(FeedRole.Bookings, -90, 90, true)]    // «Бронювання»
    // Актуальне is a week either way: its rows already read, and a divider every few rows is noise.
    [InlineData(FeedRole.Student, -7, 7, false)]
    // Relationship feeds have no time axis — "new" is a sort order, not an instant.
    [InlineData(FeedRole.NewStudents, -90, 90, false)]
    [InlineData(FeedRole.Discover, -90, 90, false)]
    // A catalogue has no clock anywhere in it (#2512) — there is nothing to divide.
    [InlineData(FeedRole.Products, -90, 90, false)]
    public void DayMarkers_AppearOnlyInTimeAxisCells_WhoseWindowIsLongerThanAWeek(
        FeedRole role, int fromDays, int toDays, bool expected)
        => Assert.Equal(expected, FeedDayMarkerRule.ShouldMarkDays(role, Now.AddDays(fromDays), Now.AddDays(toDays)));

    // One divider per DAY, not one per row — it appears where the day changes and nowhere else.
    [Fact]
    public void DayLabel_IsGiven_OnlyToTheFirstRowOfEachDay()
    {
        var rows = new IFeedItem[]
        {
            new Row(Now),                            // first row of its day → labelled
            new Row(Now.AddHours(-2)),               // same day             → none
            new Row(Now.AddDays(-1)),                // the day changed      → labelled
            new Row(Now.AddDays(-1).AddHours(-3)),   // same day             → none
        };

        Assert.NotNull(FeedDayMarkerRule.DayLabel(rows, 0, Studio));
        Assert.Null(FeedDayMarkerRule.DayLabel(rows, 1, Studio));
        Assert.NotNull(FeedDayMarkerRule.DayLabel(rows, 2, Studio));
        Assert.Null(FeedDayMarkerRule.DayLabel(rows, 3, Studio));
    }

    // A row that does not know when it is may not be given a day (#2512 — the T-shirt with a timestamp).
    [Fact]
    public void DayLabel_IsNeverGiven_ToARowWithNoTime()
        => Assert.Null(FeedDayMarkerRule.DayLabel([new Row(Now, HasTime: false)], 0, Studio));

    private sealed record Row(DateTimeOffset When, bool HasTime = true) : IFeedItem
    {
        Guid IFeedItem.Id => Guid.Empty;
        string IFeedItem.Title => string.Empty;
        DateTimeOffset IFeedItem.FeedTime => When;
        string? IFeedItem.AccentElement => null;
        bool IFeedItem.HasTime => HasTime;
        FeedItemKind IFeedItem.Kind => FeedItemKind.Other;
    }
}
