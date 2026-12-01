using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace FlowOS.Tests.Component;

// #2481 — the day divider's RULE, which IS the change: a marker is derived from the data (the cell's rows
// span two or more distinct days) and from the cell having a clock at all, never from a hand-kept list of
// "cells that get dates". A list would need maintaining and would drift; a rule cannot.
//
// #6862 widened it: the relative-day word under every row is gone, so the divider is the only carrier of a
// date. The window-longer-than-a-week gate, the Актуальне/Student exceptions and #5944's density gate are
// retired, and these tests pin that they stay retired — plus the places the rule must stay SILENT: a cell
// with no time axis, and a cell whose rows all fall on one day.
public sealed class FeedDayMarkerTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 13, 12, 0, 0, TimeSpan.Zero);

    // The day a row falls on is the STUDIO's day, not the server's (#3058), so the rule takes the zone as
    // an argument. Midday UTC is the same date in Kyiv, so these cases read identically either way.
    private static readonly StudioTime Studio = new(new ConfigurationBuilder().Build());

    private static readonly IFeedItem[] TwoDays = [new Row(Now), new Row(Now.AddDays(-1))];

    [Theory]
    [InlineData(FeedRole.Payments)]
    [InlineData(FeedRole.Clients)]
    [InlineData(FeedRole.Slots)]
    // #6862 — Актуальне and the Student role were exceptions; the day word they leaned on is gone.
    [InlineData(FeedRole.Student)]
    [InlineData(FeedRole.Teacher)]
    [InlineData(FeedRole.Host)]
    public void DayMarkers_AppearInEveryDatedCell_WhoseRowsSpanTwoDays(FeedRole role)
        => Assert.True(FeedDayMarkerRule.ShouldMarkDays(role, TwoDays, Studio));

    [Theory]
    // Relationship feeds have no time axis — "new" is a sort order, not an instant.
    [InlineData(FeedRole.NewStudents)]
    // A catalogue has no clock anywhere in it (#2512) — there is nothing to divide.
    [InlineData(FeedRole.Products)]
    public void DayMarkers_AreSilent_InCellsWithNoTimeAxis(FeedRole role)
        => Assert.False(FeedDayMarkerRule.ShouldMarkDays(role, TwoDays, Studio));

    // #6862 — #5944's density gate is retired: one row per day is the ordinary shape of a small studio, and
    // with the day word gone each divider is the only carrier of its row's date.
    [Fact]
    public void DayMarkers_Appear_WhenEveryDayHoldsASingleRow()
    {
        var sparse = Enumerable.Range(0, 60).Select(d => (IFeedItem)new Row(Now.AddDays(-d))).ToArray();

        Assert.True(FeedDayMarkerRule.ShouldMarkDays(FeedRole.Clients, sparse, Studio));
    }

    // A cell whose rows all fall on one day has nothing to divide — the one-day period segment.
    [Fact]
    public void DayMarkers_AreSilent_WhenEveryRowFallsOnOneDay()
    {
        IFeedItem[] oneDay = [new Row(Now), new Row(Now.AddHours(-2)), new Row(Now.AddHours(-4))];

        Assert.False(FeedDayMarkerRule.ShouldMarkDays(FeedRole.Student, oneDay, Studio));
    }

    // #11665, owner 28.11 — «Запити» of the teacher is the one cell that dates a single day too: its rows say a time and nothing about the day, and a request the
    // teacher has not answered must say which day it is for.
    [Fact]
    public void DayMarkers_InTheTeachersRequests_AppearEvenWhenEveryRowFallsOnOneDay()
    {
        IFeedItem[] oneDay = [new Row(Now), new Row(Now.AddHours(1))];

        Assert.True(FeedDayMarkerRule.ShouldMarkDays(FeedRole.SessionInterest, oneDay, Studio));
        Assert.True(FeedDayMarkerRule.ShouldMarkDays(FeedRole.SessionInterest, oneDay[..1], Studio));
        Assert.False(FeedDayMarkerRule.ShouldMarkDays(FeedRole.SessionInterest, [], Studio));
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
            FeedRole.NewStudents, FeedRole.Practitioners, FeedRole.Products,
            FeedRole.Favorites, FeedRole.StudentInterest, FeedRole.Trust, FeedRole.RentLedger,
        ];

        foreach (var role in Enum.GetValues<FeedRole>())
            Assert.Equal(!timeless.Contains(role), FeedDayMarkerRule.HasTimelineAxis(role));
    }

    // A row with no time belongs to no day, so it can never make a cell span two — the same guard DayLabel
    // applies (#2512), asserted here so the span term cannot drift from it.
    [Fact]
    public void DayMarkers_AreSilent_WhenOnlyOneRowHasATime()
    {
        IFeedItem[] timeless = [new Row(Now), new Row(Now.AddDays(-1), HasTime: false)];

        Assert.False(FeedDayMarkerRule.ShouldMarkDays(FeedRole.Clients, timeless, Studio));
    }

    // An empty cell spans no days, so it gets no dividers.
    [Fact]
    public void DayMarkers_AreSilent_ForAnEmptyCell()
        => Assert.False(FeedDayMarkerRule.ShouldMarkDays(FeedRole.Clients, [], Studio));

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

    // A row with no time belongs to no day: it must not restart the day it sits inside.
    [Fact]
    public void DayLabel_IsNotRepeated_AcrossARowWithNoTime()
    {
        var rows = new IFeedItem[] { new Row(Now), new Row(Now, HasTime: false), new Row(Now.AddHours(-1)) };

        Assert.NotNull(FeedDayMarkerRule.DayLabel(rows, 0, Studio));
        Assert.Null(FeedDayMarkerRule.DayLabel(rows, 2, Studio));
    }

    // The divider is the only date on a row, so one outside the current year must name its year.
    [Fact]
    public void DayLabel_NamesTheYear_OnlyOutsideTheCurrentYear()
    {
        var thisYear = new IFeedItem[] { new Row(DateTimeOffset.UtcNow.Date.AddHours(12)) };
        var lastYear = new IFeedItem[] { new Row(DateTimeOffset.UtcNow.Date.AddYears(-1).AddHours(12)) };

        Assert.DoesNotContain((DateTimeOffset.UtcNow.Year).ToString(), FeedDayMarkerRule.DayLabel(thisYear, 0, Studio));
        Assert.EndsWith((DateTimeOffset.UtcNow.Year - 1).ToString(), FeedDayMarkerRule.DayLabel(lastYear, 0, Studio));
    }

    // #8766 — the divider's halves: today and tomorrow are named, any other day gets its weekday as the word and
    // the date alone on the right. Today/tomorrow carry the weekday in the date, so it is not said twice.
    [Fact]
    public void DayParts_NameTodayAndTomorrow_AndFallBackToTheWeekday()
    {
        // A fixed clock: the rows are today, tomorrow and five days on, whatever the real date is.
        var studio = new StudioTime(new ConfigurationBuilder().Build(), new FixedClock(Now));
        var rows = new IFeedItem[] { new Row(Now), new Row(Now.AddDays(1)), new Row(Now.AddDays(5)) };

        var today = FeedDayMarkerRule.DayParts(rows, 0, studio, "Today", "Tomorrow");
        var tomorrow = FeedDayMarkerRule.DayParts(rows, 1, studio, "Today", "Tomorrow");
        var later = FeedDayMarkerRule.DayParts(rows, 2, studio, "Today", "Tomorrow");

        Assert.Equal("Today", today.Word);
        Assert.Contains(",", today.Date);
        Assert.Equal("Tomorrow", tomorrow.Word);
        Assert.Contains(",", tomorrow.Date);
        Assert.NotEqual("Today", later.Word);
        Assert.NotEqual("Tomorrow", later.Word);
        Assert.DoesNotContain(",", later.Date);
        Assert.True(char.IsUpper(later.Word[0]));
    }

    // A row that does not know when it is may not be given a day (#2512 — the T-shirt with a timestamp).
    [Fact]
    public void DayLabel_IsNeverGiven_ToARowWithNoTime()
        => Assert.Null(FeedDayMarkerRule.DayLabel([new Row(Now, HasTime: false)], 0, Studio));

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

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
