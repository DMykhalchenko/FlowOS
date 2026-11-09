// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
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

    // D52-K6g (owner 09.11 18:24): under the pinned «Записатися» of the public page there is no plate — the foot paints no background of its own and
    // is no wider than the key; the readability fade above the key paints nothing (a masked blur), because the page gradient it would have to match
    // is drawn over the whole document and no overlay lines up with it at every scroll position.
    [Fact]
    public void TheFoot_PaintsNoPlate_AndItsFadePaintsNothing()
    {
        var css = ReadCss();
        var foot = Rule(css, @"\.pub-desk-actions\s*\{");
        var fade = Rule(css, @"\.pub-desk-actions::before\s*\{");

        Assert.DoesNotContain("background", foot);
        Assert.DoesNotContain("padding: 12px 0 24px", foot);
        Assert.DoesNotContain("background", fade);
        Assert.Contains("mask-image", fade);
        Assert.Contains("backdrop-filter", fade);
    }

    // D52-K6g (owner 09.11 20:00): the book key is opaque — its tint sits on the key's own face (the page gradient of K6c), not on transparency.
    [Fact]
    public void TheBookKey_IsOpaque_TheTintLiesOnTheKeysOwnFace()
    {
        var key = Rule(ReadCss(), @"\.pub-desk-book\s*\{");

        Assert.Contains("var(--key-face-fill)", key);
        Assert.DoesNotMatch(@"background:\s*var\(--take-glow\)\s*;", key);
    }

    private static string Rule(string css, string selectorPattern)
    {
        var m = Regex.Match(css, selectorPattern + @"(?<body>[^}]*)\}");
        Assert.True(m.Success, $"CSS rule '{selectorPattern}' not found");
        return m.Groups["body"].Value;
    }

    private static string ReadCss()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        var css = File.ReadAllText(Path.Combine(dir!, "src", "Web", "FlowOS.Web", "Components", "Shared", "PublicDeskFrame.razor.css"));
        return Regex.Replace(css, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
    }
}
