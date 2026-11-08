// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Memberships;

namespace FlowOS.Tests.Component;

// Board Memberships: the three figures at the head of the «Абонементи» cell.
public sealed class MembershipsStripTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Now = new(2026, 11, 8, 12, 0, 0, TimeSpan.Zero);

    private static TenantMembershipView View(string status, bool lapsed = false) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Client", "Plan", status, 4, Now.AddDays(-30), Now.AddDays(30), HasLapsed: lapsed);

    [Fact]
    public void Counts_TakeTheStatuses_AndLeaveALapsedMembershipOut()
    {
        var counts = MembershipCounts.From(
            [View("Active"), View("Active"), View("Active", lapsed: true), View("Suspended"), View("Suspended", lapsed: true), View("Expired")],
            expiring: 1);

        Assert.Equal(new MembershipCounts(2, 1, 1), counts);
    }

    [Fact]
    public void NothingRunning_IsThreeZeros()
    {
        Assert.Equal(new MembershipCounts(0, 0, 0), MembershipCounts.From([], expiring: 0));
    }

    [Fact]
    public void Strip_DrawsTheThreeFigures_InTheBoardOrder()
    {
        var cut = Render<MembershipsStrip>(p => p.Add(c => c.Counts, new MembershipCounts(42, 6, 2)));

        Assert.Equal(["42", "6", "2"], cut.FindAll(".mstrip-n").Select(n => n.TextContent));
        Assert.Single(cut.FindAll(".mstrip-n--due"));
        Assert.Equal(3, cut.FindAll(".mstrip-k").Count);
    }
}
