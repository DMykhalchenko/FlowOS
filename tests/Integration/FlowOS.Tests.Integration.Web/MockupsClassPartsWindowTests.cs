// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Seeding;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

public sealed class MockupsClassPartsWindowTests
{
    private static readonly DateTimeOffset Latest = new(2026, 10, 28, 19, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Length = MockupsClassPartsScenario.ClassLength;

    [Fact]
    public void LatestFreeEnd_EmptyHall_KeepsTheRequestedEnd()
    {
        var end = MockupsClassPartsScenario.LatestFreeEnd(Latest, Length, []);

        Assert.Equal(Latest, end);
    }

    [Fact]
    public void LatestFreeEnd_ClassInsideTheWindow_MovesBeforeIt()
    {
        var busy = new[] { (Latest.AddMinutes(-120), Latest.AddMinutes(-60)) };

        var end = MockupsClassPartsScenario.LatestFreeEnd(Latest, Length, busy);

        Assert.True(end <= busy[0].Item1 || end - Length >= busy[0].Item2);
        Assert.True(end < Latest);
    }

    [Fact]
    public void LatestFreeEnd_ClassStartingExactlyAtTheEnd_DoesNotOverlap()
    {
        var busy = new[] { (Latest, Latest.AddMinutes(60)) };

        var end = MockupsClassPartsScenario.LatestFreeEnd(Latest, Length, busy);

        Assert.Equal(Latest, end);
    }

    [Fact]
    public void LatestFreeEnd_ClassEndingExactlyAtTheStart_DoesNotOverlap()
    {
        var busy = new[] { (Latest - Length - TimeSpan.FromMinutes(60), Latest - Length) };

        var end = MockupsClassPartsScenario.LatestFreeEnd(Latest, Length, busy);

        Assert.Equal(Latest, end);
    }

    [Fact]
    public void LatestFreeEnd_NeverMovesForward_AndStaysOnTheHalfHourGrid()
    {
        var busy = new[] { (Latest.AddMinutes(-200), Latest.AddMinutes(-10)) };

        var end = MockupsClassPartsScenario.LatestFreeEnd(Latest, Length, busy);

        Assert.True(end <= Latest);
        Assert.Equal(0, (Latest - end).TotalMinutes % 30);
    }

    [Fact]
    public void LatestFreeEnd_HallBusyForTwoDays_Throws()
    {
        var busy = new[] { (Latest.AddDays(-4), Latest.AddHours(1)) };

        var ex = Assert.Throws<InvalidOperationException>(() => MockupsClassPartsScenario.LatestFreeEnd(Latest, Length, busy));

        Assert.Equal("seed.class_parts_no_free_window", ex.Message);
    }
}
