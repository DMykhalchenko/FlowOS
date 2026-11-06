// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Leasing;
using Xunit;

namespace FlowOS.Tests.Component;

// #9605 (owner, «Простори» → «Оренда приміщень»): the row's subject is the SPACE, so its disc carries the space's initial — never an
// empty disc — and the detail line's glyph reads at 12 px (the `room` outline read as a plain rectangle).
public sealed class LeasedHallRowAvatarTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Now = new(2026, 11, 5, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void LeasedHallRow_WithoutAnyPhoto_DrawsTheSpacesInitialNotAnEmptyDisc()
    {
        var cut = Render<FlowCard>(p => p.Add(x => x.Item, new LeasedHallFeedItem(Lease("Proposed"), Now, StudioClock)));

        Assert.Equal("S", cut.Find(".lr-disc").TextContent);
        Assert.Empty(cut.FindAll(".fc-avatar"));
    }

    [Fact]
    public void LeasedHallRow_IsTheSharedListRow_StudioNameOverHallWindowRate_StatusOnTheRight()
    {
        var item = new LeasedHallFeedItem(Lease("Proposed"), Now, StudioClock);
        var cut = Render<FlowCard>(p => p.Add(x => x.Item, item));

        Assert.Equal("Sakura Yoga Studio", cut.Find(".lr-name").TextContent);
        Assert.Equal(((IEventFeedItem)item).Location, cut.Find(".lr-detail").TextContent);
        Assert.Equal(((IEventFeedItem)item).StudioName, cut.Find(".lr-amount").TextContent);
    }

    [Fact]
    public void LeaseRows_CarryACalendarGlyphNotTheRoomRectangle()
    {
        Assert.Equal("calendar", ((IEventFeedItem)new LeasedHallFeedItem(Lease("Active"), Now, StudioClock)).MetaIcon);
        Assert.Equal("calendar", ((IEventFeedItem)new HostLeaseFeedItem(Lease("Active"), Now, StudioClock)).MetaIcon);
    }

    [Fact]
    public void HostLeaseRow_DrawsTheGranteesInitialOnItsDisc()
    {
        var cut = Render<FlowCard>(p => p.Add(x => x.Item, new HostLeaseFeedItem(Lease("Proposed"), Now, StudioClock)));

        Assert.Equal("Д", cut.Find(".lr-disc").TextContent);
    }

    private static HostLeaseDto Lease(string status)
    {
        var now = Now;
        return new HostLeaseDto(
            Guid.NewGuid(), Guid.NewGuid(), StudioName: "Sakura Yoga Studio", GranteeActorId: Guid.NewGuid(),
            GranteeDisplayName: "Демо Викладач", HallId: null, HallName: null,
            EffectiveFromUtc: now.AddDays(1), EffectiveToUtc: now.AddDays(30),
            RateKopecks: 10000, Status: status, ProposedAt: now,
            AcceptedAt: status == "Active" ? now : null, TerminatedAt: null, EndReasonCode: null);
    }
}
