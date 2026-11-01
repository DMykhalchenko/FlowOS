// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.CRM;
using Xunit;

namespace FlowOS.Tests.Component;

// #8286 — «Ходять · Нові · Зникли» by attendance over one 30-day constant (DEC-277 D27-S3 / K5).
public sealed class ClientSegmentsTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 26, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Of_NoVisits_IsInNoSegment() => Assert.Null(ClientSegments.Of(null, Now));

    [Fact]
    public void Of_FirstVisitWithinThreshold_IsNew() =>
        Assert.Equal(ClientSegment.New, ClientSegments.Of(new(Now.AddDays(-30), Now.AddDays(-1), 4), Now));

    [Fact]
    public void Of_FirstVisitJustPastThresholdButRecentLastVisit_IsWalking() =>
        Assert.Equal(ClientSegment.Walking, ClientSegments.Of(new(Now.AddDays(-31), Now.AddDays(-30), 4), Now));

    [Fact]
    public void Of_LastVisitPastThreshold_IsGone() =>
        Assert.Equal(ClientSegment.Gone, ClientSegments.Of(new(Now.AddDays(-90), Now.AddDays(-31), 4), Now));

    [Fact]
    public void Of_AVisitDatedAfterNow_CountsAsRecent() =>
        Assert.Equal(ClientSegment.Walking, ClientSegments.Of(new(Now.AddDays(-90), Now.AddDays(2), 4), Now));

    [Fact]
    public void Of_ASingleFirstVisitTenDaysAgo_IsOnlyNew() =>
        Assert.Equal(ClientSegment.New, ClientSegments.Of(new(Now.AddDays(-10), Now.AddDays(-10), 1), Now));

    [Fact]
    public void Of_VisitsThreeAndFortyDaysAgo_IsOnlyWalking() =>
        Assert.Equal(ClientSegment.Walking, ClientSegments.Of(new(Now.AddDays(-40), Now.AddDays(-3), 2), Now));

    [Fact]
    public void Of_TheLastVisitFortyFiveDaysAgo_IsOnlyGone() =>
        Assert.Equal(ClientSegment.Gone, ClientSegments.Of(new(Now.AddDays(-60), Now.AddDays(-45), 3), Now));

    [Theory]
    [InlineData(29, ClientSegment.New)]
    [InlineData(30, ClientSegment.New)]
    [InlineData(31, ClientSegment.Walking)]
    public void Of_TheFirstVisitAtTheEdgeOfTheThreshold_FollowsTheOneConstant(int daysAgo, ClientSegment expected) =>
        Assert.Equal(expected, ClientSegments.Of(new(Now.AddDays(-daysAgo), Now.AddDays(-1), 4), Now));

    [Theory]
    [InlineData(29, ClientSegment.Walking)]
    [InlineData(30, ClientSegment.Walking)]
    [InlineData(31, ClientSegment.Gone)]
    public void Of_TheLastVisitAtTheEdgeOfTheThreshold_FollowsTheOneConstant(int daysAgo, ClientSegment expected) =>
        Assert.Equal(expected, ClientSegments.Of(new(Now.AddDays(-90), Now.AddDays(-daysAgo), 4), Now));
}
