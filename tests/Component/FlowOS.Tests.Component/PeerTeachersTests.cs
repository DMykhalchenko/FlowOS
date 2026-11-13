// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.Components.Shared;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #10318 (boards PublicProfileSched, DeskPublic) — the block draws a heading and one link per teacher to their page, and nothing at all when the service has none to offer.
public sealed class PeerTeachersTests : FlowOSTestContext
{
    private sealed class Peers(ClassCataloguePeers? answer) : IClassCataloguePeers
    {
        public Task<ClassCataloguePeers?> ForTeacherAsync(string teacherSlug, CancellationToken cancellationToken) => Task.FromResult(answer);
    }

    [Fact]
    public void DrawsTheHeadingAndALinkPerTeacher()
    {
        Services.AddSingleton<IClassCataloguePeers>(new Peers(new ClassCataloguePeers("Інші викладачі напряму «Йога» у Києві", "Йога",
            [new ClassCataloguePeer("olena", "Олена Коваль", "Хатха-йога"), new ClassCataloguePeer("iryna", "Ірина Мельник", "")])));

        var cut = Render<PeerTeachers>(p => p.Add(c => c.TeacherSlug, "olha"));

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
        Services.AddSingleton<IClassCataloguePeers>(new Peers(null));

        var cut = Render<PeerTeachers>(p => p.Add(c => c.TeacherSlug, "olha"));

        Assert.Empty(cut.Markup.Trim());
    }
}
