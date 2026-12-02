// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.Web.Booking;
using Xunit;
using BookedThrough = FlowOS.Modules.Booking.Domain.ValueObjects.BookedThrough;

namespace FlowOS.Tests.Component;

// #7635 (DEC-341, board EventDesk) — the «звідки» word: an entry point's mark first, then the door, else nothing.
public sealed class RosterEntryPointsTests
{
    private static AttributionInfo? Mark(string source, string medium) => AttributionInfo.Capture(source, medium, null, null, null, null);

    [Fact]
    public void AnEntryPointsMark_NamesTheEntryPoint_WhateverTheDoor()
    {
        Assert.Equal(RosterEntryPoint.Qr, RosterEntryPoints.Of(Mark("qr", "flowos"), BookedThrough.PublicPage));
        Assert.Equal(RosterEntryPoint.Widget, RosterEntryPoints.Of(Mark("widget", "flowos"), BookedThrough.PublicPage));
        Assert.Equal(RosterEntryPoint.Maps, RosterEntryPoints.Of(Mark("maps", "flowos"), BookedThrough.App));
    }

    [Fact]
    public void WithoutAnEntryPointsMark_TheDoorSpeaks()
    {
        Assert.Equal(RosterEntryPoint.PublicPage, RosterEntryPoints.Of(Mark("link", "flowos"), BookedThrough.PublicPage));
        Assert.Equal(RosterEntryPoint.PublicPage, RosterEntryPoints.Of(Mark("instagram", "social"), BookedThrough.PublicPage));
        Assert.Equal(RosterEntryPoint.App, RosterEntryPoints.Of(null, BookedThrough.App));
    }

    [Fact]
    public void NeitherMarkNorDoor_SaysNothing()
    {
        Assert.Null(RosterEntryPoints.Of(null, null));
        Assert.Null(RosterEntryPoints.Of(Mark("instagram", "social"), null));
    }
}
