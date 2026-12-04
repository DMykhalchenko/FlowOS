// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Relationships;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-X29b (#11658) — «Коли зручно» is a weekday and a time; the request's window is the next such moment on the studio clock, strictly after now.
public sealed class ProposeSessionStateTests
{
    // Tuesday 15 Sep 2026, 12:00Z = 15:00 in Kyiv (+3, summer time).
    private static readonly DateTimeOffset Now = new(2026, 9, 15, 12, 0, 0, TimeSpan.Zero);

    private static StudioTime ClockAt(DateTimeOffset now) => new(new ConfigurationBuilder().Build(), new FixedClock(now));

    [Fact]
    public void ALaterWeekday_IsThisWeek()
    {
        var window = ProposeSessionState.NextWindow(ClockAt(Now), DayOfWeek.Thursday, new TimeOnly(18, 0));

        Assert.Equal(new DateTimeOffset(2026, 9, 17, 15, 0, 0, TimeSpan.Zero), window);
    }

    [Fact]
    public void Today_LaterTheSameDay_IsToday()
    {
        var window = ProposeSessionState.NextWindow(ClockAt(Now), DayOfWeek.Tuesday, new TimeOnly(18, 0));

        Assert.Equal(new DateTimeOffset(2026, 9, 15, 15, 0, 0, TimeSpan.Zero), window);
    }

    [Fact]
    public void Today_AnHourAlreadyGone_IsNextWeek()
    {
        var window = ProposeSessionState.NextWindow(ClockAt(Now), DayOfWeek.Tuesday, new TimeOnly(9, 0));

        Assert.Equal(new DateTimeOffset(2026, 9, 22, 6, 0, 0, TimeSpan.Zero), window);
    }

    [Fact]
    public void Today_ExactlyNow_IsNextWeek_BecauseTheWindowMustBeInTheFuture()
    {
        var window = ProposeSessionState.NextWindow(ClockAt(Now), DayOfWeek.Tuesday, new TimeOnly(15, 0));

        Assert.Equal(new DateTimeOffset(2026, 9, 22, 12, 0, 0, TimeSpan.Zero), window);
    }

    [Fact]
    public void AnEarlierWeekday_IsNextWeek()
    {
        var window = ProposeSessionState.NextWindow(ClockAt(Now), DayOfWeek.Monday, new TimeOnly(18, 0));

        Assert.Equal(new DateTimeOffset(2026, 9, 21, 15, 0, 0, TimeSpan.Zero), window);
    }

    [Fact]
    public void AWindowAcrossTheChangeToWinterTime_TakesTheWinterOffset()
    {
        // Saturday 24 Oct 2026, 12:00Z; Kyiv leaves summer time on Sunday 25 Oct. Monday 18:00 is then +2.
        var window = ProposeSessionState.NextWindow(ClockAt(new DateTimeOffset(2026, 10, 24, 12, 0, 0, TimeSpan.Zero)), DayOfWeek.Monday, new TimeOnly(18, 0));

        Assert.Equal(new DateTimeOffset(2026, 10, 26, 16, 0, 0, TimeSpan.Zero), window);
    }

    [Fact]
    public void OpenAndClose_RaiseChangedOnlyOnAChange()
    {
        var state = new ProposeSessionState();
        var raised = 0;
        state.Changed += () => raised++;

        state.Open();
        state.Open();
        state.Close();
        state.Close();

        Assert.Equal(2, raised);
        Assert.False(state.IsOpen);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
