// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed class WeekVisibleHoursTests
{
    [Fact]
    public void Auto_AnHourBeforeTheFirstToTheHourAfterTheLast()
    {
        Assert.Equal((8, 22), WeekVisibleHours.Auto([(9, 10), (13, 14), (21, 22)]));
    }

    [Fact]
    public void Auto_AnEmptyWeek_IsTheBoardsEightToTwenty()
    {
        Assert.Equal((8, 20), WeekVisibleHours.Auto([]));
    }

    [Fact]
    public void Auto_AnEarlyAndALateClass_IsSixToTwentyTwo()
    {
        Assert.Equal((6, 22), WeekVisibleHours.Auto([(7, 8), (21, 22)]));
    }

    [Fact]
    public void Auto_AShortSpan_GrowsToEightHours_AtItsEndFirstThenItsStart()
    {
        Assert.Equal((16, 24), WeekVisibleHours.Auto([(18, 19)]));
    }

    [Fact]
    public void Auto_NeverCutsAClassThatEndsAfterTheLastStartHour()
    {
        Assert.Equal((8, 23), WeekVisibleHours.Auto([(9, 10), (20, 23)]));
    }

    [Theory]
    [InlineData(7, 22, 7, 22)]
    [InlineData(10, 11, 10, 18)]
    [InlineData(22, 3, 16, 24)]
    public void Own_IsMadeValid(int from, int to, int expectedFrom, int expectedTo)
    {
        Assert.Equal((expectedFrom, expectedTo), WeekVisibleHours.Own(from, to));
    }
}
