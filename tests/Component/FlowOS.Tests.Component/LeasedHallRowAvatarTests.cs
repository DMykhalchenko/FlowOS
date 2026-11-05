// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Leasing;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace FlowOS.Tests.Component;

// #9605 (owner, «Простори» → «Оренда приміщень»): the row's subject is the SPACE, so its disc carries the space's initial — never an
// empty disc — and the detail line's glyph reads at 12 px (the `room` outline read as a plain rectangle).
public sealed class LeasedHallRowAvatarTests : FlowOSTestContext
{
    private static readonly StudioTime StudioClock = new(new ConfigurationBuilder().Build());

    [Fact]
    public void LeasedHallRow_WithoutAnyPhoto_DrawsTheSpacesInitialNotAnEmptyDisc()
    {
        var cut = Render<FlowCard>(p => p.Add(x => x.Item, new LeasedHallFeedItem(Lease("Proposed"), DateTimeOffset.UtcNow, StudioClock)));

        Assert.Equal("S", cut.Find(".lr-disc").TextContent);
        Assert.Empty(cut.FindAll(".fc-avatar"));
    }

    [Fact]
    public void LeasedHallRow_IsTheSharedListRow_StudioNameOverHallWindowRate_StatusOnTheRight()
    {
        var item = new LeasedHallFeedItem(Lease("Proposed"), DateTimeOffset.UtcNow, StudioClock);
        var cut = Render<FlowCard>(p => p.Add(x => x.Item, item));

        Assert.Equal("Sakura Yoga Studio", cut.Find(".lr-name").TextContent);
        Assert.Equal(((IEventFeedItem)item).Location, cut.Find(".lr-detail").TextContent);
        Assert.Equal(((IEventFeedItem)item).StudioName, cut.Find(".lr-amount").TextContent);
    }

    [Fact]
    public void LeaseRows_CarryACalendarGlyphNotTheRoomRectangle()
    {
        Assert.Equal("calendar", ((IEventFeedItem)new LeasedHallFeedItem(Lease("Active"), DateTimeOffset.UtcNow, StudioClock)).MetaIcon);
        Assert.Equal("calendar", ((IEventFeedItem)new HostLeaseFeedItem(Lease("Active"), DateTimeOffset.UtcNow, StudioClock)).MetaIcon);
    }

    [Fact]
    public void HostLeaseRow_DrawsTheGranteesInitialOnItsDisc()
    {
        var cut = Render<FlowCard>(p => p.Add(x => x.Item, new HostLeaseFeedItem(Lease("Proposed"), DateTimeOffset.UtcNow, StudioClock)));

        Assert.Equal("Д", cut.Find(".lr-disc").TextContent);
    }

    private static HostLeaseDto Lease(string status)
    {
        var now = DateTimeOffset.UtcNow;
        return new HostLeaseDto(
            Guid.NewGuid(), Guid.NewGuid(), StudioName: "Sakura Yoga Studio", GranteeActorId: Guid.NewGuid(),
            GranteeDisplayName: "Демо Викладач", HallId: null, HallName: null,
            EffectiveFromUtc: now.AddDays(1), EffectiveToUtc: now.AddDays(30),
            RateKopecks: 10000, Status: status, ProposedAt: now,
            AcceptedAt: status == "Active" ? now : null, TerminatedAt: null, EndReasonCode: null);
    }
}
