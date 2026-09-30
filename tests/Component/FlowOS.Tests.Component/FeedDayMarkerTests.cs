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

    // The Theory below is about the ROLE and the WINDOW, so its rows must never be what decides the
    // answer: two rows on one day satisfy the density term in every case, leaving the role and the window
    // as the only variables.
    private static readonly IFeedItem[] Dense = [new Row(Now), new Row(Now.AddHours(-1))];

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
        => Assert.Equal(expected, FeedDayMarkerRule.ShouldMarkDays(
            role, Now.AddDays(fromDays), Now.AddDays(toDays), Dense, Studio));

    // #5944 — the density term. A cell qualifies by its window, but a divider still has to GROUP something:
    // the measured «Клієнти» case was 60 dividers for 63 rows, one per row, each at full strength beside
    // rows the drum had receded to .68.
    [Fact]
    public void DayMarkers_AreSilent_WhenNoDayGroupsMoreThanOneRow()
    {
        // 60 days, one row each — the ordinary shape of a studio taking one client a day, and the exact
        // case that produced a divider per row.
        var sparse = Enumerable.Range(0, 60).Select(d => (IFeedItem)new Row(Now.AddDays(-d))).ToArray();

        Assert.False(FeedDayMarkerRule.ShouldMarkDays(FeedRole.Clients, Now.AddDays(-365), Now, sparse, Studio));
    }

    // The gate is per CELL, not per day: one genuinely grouped day turns the dividers on for the whole
    // cell, because a boundary that appears only on dense days would leave a lone row reading as the
    // continuation of the group above it.
    [Fact]
    public void DayMarkers_AppearForTheWholeCell_AsSoonAsAnyDayGroups()
    {
        IFeedItem[] mixed =
        [
            new Row(Now),                  // a day with two rows …
            new Row(Now.AddHours(-2)),
            new Row(Now.AddDays(-1)),      // … beside days with one
            new Row(Now.AddDays(-2)),
        ];

        Assert.True(FeedDayMarkerRule.ShouldMarkDays(FeedRole.Clients, Now.AddDays(-365), Now, mixed, Studio));
    }

    // #6190 — FlowFeedToolbar's period scope now delegates its own «зараз»-axis question to this same
    // Timeless split (`FeedDayMarkerRule.HasTimelineAxis`) instead of keeping a second, narrower role
    // list, so the two gates can no longer silently disagree. Enumerated over every FeedRole so a role
    // added to the enum without a decision either way fails loudly here rather than defaulting silently.
    [Fact]
    public void HasTimelineAxis_IsExactlyNotTimeless_ForEveryFeedRole()
    {
        FeedRole[] timeless =
        [
            FeedRole.NewStudents, FeedRole.Discover, FeedRole.Practitioners, FeedRole.Products,
            FeedRole.Favorites, FeedRole.MembershipPlans, FeedRole.StudentInterest,
        ];

        foreach (var role in Enum.GetValues<FeedRole>())
            Assert.Equal(!timeless.Contains(role), FeedDayMarkerRule.HasTimelineAxis(role));
    }

    // A row with no time belongs to no day, so it can neither be grouped nor make a day dense — the same
    // guard DayLabel applies (#2512), asserted here so the density term cannot drift from it.
    [Fact]
    public void DayMarkers_AreSilent_WhenTheOnlyRowsSharingADay_HaveNoTime()
    {
        IFeedItem[] timeless = [new Row(Now, HasTime: false), new Row(Now, HasTime: false)];

        Assert.False(FeedDayMarkerRule.ShouldMarkDays(FeedRole.Clients, Now.AddDays(-365), Now, timeless, Studio));
    }

    // An empty cell groups nothing, and asking before the loader has run is exactly how the gate would be
    // computed against no rows — FeedPage therefore decides AFTER the load (#5944).
    [Fact]
    public void DayMarkers_AreSilent_ForAnEmptyCell()
        => Assert.False(FeedDayMarkerRule.ShouldMarkDays(FeedRole.Clients, Now.AddDays(-365), Now, [], Studio));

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
