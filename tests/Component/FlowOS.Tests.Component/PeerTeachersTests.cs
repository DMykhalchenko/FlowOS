// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// #10318 (boards PublicProfileSched, DeskPublic) — the block draws a heading and one link per teacher to their page, and nothing at all when there is none to offer.
public sealed class PeerTeachersTests : FlowOSTestContext
{
    [Fact]
    public void DrawsTheHeadingAndALinkPerTeacher()
    {
        var cut = Render<PeerTeachers>(p => p.Add(c => c.Block, new ClassCataloguePeers("Інші викладачі напряму «Йога» у Києві", "Йога",
            [new ClassCataloguePeer("olena", "Олена Коваль", "Хатха-йога"), new ClassCataloguePeer("iryna", "Ірина Мельник", "")])));

        Assert.Equal("Інші викладачі напряму «Йога» у Києві", cut.Find(".peers-h").TextContent);
        var rows = cut.FindAll(".peers-row");
        Assert.Equal(["/p/olena", "/p/iryna"], rows.Select(r => r.GetAttribute("href")));
        Assert.Equal("О", rows[0].QuerySelector(".peers-mark")!.TextContent);
        Assert.Contains("Хатха-йога", rows[0].TextContent);
        Assert.Empty(rows[1].QuerySelectorAll(".peers-sub"));
    }

    [Fact]
    public void DrawsNothing_WhenThereIsNoBlock()
    {
        var cut = Render<PeerTeachers>(p => p.Add(c => c.Block, null));

        Assert.Empty(cut.Markup.Trim());
    }
}
