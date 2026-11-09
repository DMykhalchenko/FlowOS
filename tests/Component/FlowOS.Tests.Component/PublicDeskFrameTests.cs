// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;

namespace FlowOS.Tests.Component;

// D52-K14 B1 (#9874, board DeskSpaceBookNeu): with the booking panel open the page's own booking pill is not drawn.
public sealed class PublicDeskFrameTests : FlowOSTestContext
{
    [Fact]
    public void TheBookingPill_IsDrawn_WhenNoPanelIsOpen_AndGoneWhenOne_IsOpen()
    {
        var closed = Render<PublicDeskFrame>(p => p
            .Add(x => x.Title, "Syntez")
            .Add(x => x.BookTitle, "Записатися")
            .Add(x => x.BookHref, "/s/syntez/book/1"));
        var open = Render<PublicDeskFrame>(p => p
            .Add(x => x.Title, "Syntez")
            .Add(x => x.BookTitle, "Записатися")
            .Add(x => x.BookHref, "/s/syntez/book/1")
            .Add(x => x.PanelOpen, true));

        Assert.Single(closed.FindAll("a.pub-desk-book"));
        Assert.Empty(open.FindAll(".pub-desk-book"));
    }
}
